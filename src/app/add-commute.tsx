import { router, Stack } from "expo-router";
import { useState } from "react";
import {
  Button as HeaderButton,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";

import { useCommutes } from "@/commutes/CommutesContext";
import { DAY_NAMES } from "@/commutes/format";
import { lineGroups } from "@/commutes/lines";
import type { NewCommute, Weekday } from "@/commutes/types";
import { Button } from "@/components/Button";
import { Chip } from "@/components/Chip";
import { TimeRow } from "@/components/TimeRow";
import { colors } from "@/theme";

const WEEKDAYS: Weekday[] = [1, 2, 3, 4, 5, 6, 7];

export default function AddCommuteScreen() {
  const { addCommute } = useCommutes();
  const [draft, setDraft] = useState<NewCommute>({
    name: "",
    lines: [],
    days: [1, 2, 3, 4, 5],
    leaveFrom: "07:45",
    leaveUntil: "08:15",
  });
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  function update(changes: Partial<NewCommute>) {
    setDraft((current) => ({ ...current, ...changes }));
    setError(null);
  }

  async function save() {
    const problem = findProblem(draft);
    if (problem) {
      setError(problem);
      return;
    }
    setSaving(true);
    try {
      await addCommute({ ...draft, name: draft.name.trim() });
      close();
    } catch {
      setError("Couldn’t save. Check your connection and try again.");
      setSaving(false);
    }
  }

  return (
    <ScrollView
      automaticallyAdjustKeyboardInsets
      keyboardShouldPersistTaps="handled"
      contentInsetAdjustmentBehavior="automatic"
      style={styles.screen}
      contentContainerStyle={styles.content}
    >
      <Stack.Screen
        options={{
          headerLeft: () => <HeaderButton title="Cancel" onPress={close} />,
        }}
      />

      <Text style={styles.heading}>Name</Text>
      <TextInput
        accessibilityLabel="Name"
        value={draft.name}
        onChangeText={(name) => update({ name })}
        placeholder="To work"
        placeholderTextColor={colors.mutedText}
        maxLength={40}
        returnKeyType="done"
        style={styles.input}
      />

      {lineGroups.map((group) => (
        <View key={group.agency} style={styles.section}>
          <Text style={styles.heading}>{group.agency} lines</Text>
          <View style={styles.chips}>
            {group.lines.map((line) => (
              <Chip
                key={line.id}
                label={line.name}
                selected={draft.lines.includes(line.id)}
                onPress={() => update({ lines: toggle(draft.lines, line.id) })}
              />
            ))}
          </View>
        </View>
      ))}

      <Text style={styles.heading}>Days</Text>
      <View style={styles.chips}>
        {WEEKDAYS.map((day) => (
          <Chip
            key={day}
            label={DAY_NAMES[day - 1]}
            selected={draft.days.includes(day)}
            onPress={() => update({ days: toggle(draft.days, day) })}
          />
        ))}
      </View>

      <Text style={styles.heading}>When you leave</Text>
      <View style={styles.card}>
        <TimeRow
          label="Earliest"
          value={draft.leaveFrom}
          onChange={(leaveFrom) => update({ leaveFrom })}
        />
        <TimeRow
          label="Latest"
          value={draft.leaveUntil}
          onChange={(leaveUntil) => update({ leaveUntil })}
        />
      </View>

      {error && (
        <Text accessibilityRole="alert" style={styles.error}>
          {error}
        </Text>
      )}
      <Button
        title={saving ? "Saving…" : "Save commute"}
        variant="filled"
        disabled={saving}
        onPress={save}
      />
    </ScrollView>
  );
}

function close() {
  router.dismissTo("/commutes");
}

function toggle<T>(items: T[], item: T): T[] {
  return items.includes(item)
    ? items.filter((other) => other !== item)
    : [...items, item];
}

function findProblem(draft: NewCommute): string | null {
  if (!draft.name.trim()) return "Give this commute a name.";
  if (draft.lines.length === 0) return "Choose at least one line.";
  if (draft.days.length === 0) return "Choose at least one day.";
  if (draft.leaveUntil <= draft.leaveFrom) {
    return "The latest time must be after the earliest time.";
  }
  return null;
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.background },
  content: {
    width: "100%",
    maxWidth: 600,
    alignSelf: "center",
    padding: 20,
    gap: 12,
  },
  section: { gap: 12 },
  heading: {
    marginTop: 8,
    fontSize: 17,
    fontWeight: "600",
    color: colors.text,
  },
  input: {
    padding: 14,
    borderRadius: 12,
    fontSize: 17,
    color: colors.text,
    backgroundColor: colors.card,
  },
  chips: { flexDirection: "row", flexWrap: "wrap", gap: 8 },
  card: {
    paddingHorizontal: 16,
    borderRadius: 16,
    backgroundColor: colors.card,
  },
  error: { fontSize: 16, fontWeight: "600", color: colors.problem },
});
