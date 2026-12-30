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

import { explainError } from "@/api/client";
import { useCommutes } from "@/commutes/CommutesContext";
import type { NewCommute } from "@/commutes/types";
import { Button } from "@/components/Button";
import { DayPicker } from "@/components/DayPicker";
import { LinePicker } from "@/components/LinePicker";
import { Segments } from "@/components/Segments";
import { TimeRow } from "@/components/TimeRow";
import { TripPlanner } from "@/components/TripPlanner";
import { colors, shared } from "@/theme";
import type { RouteOption } from "@/trips/types";

const MAX_NAME_LENGTH = 40;

export default function AddCommuteScreen() {
  const { addCommute } = useCommutes();
  const [byHand, setByHand] = useState(false);
  const [route, setRoute] = useState<RouteOption | null>(null);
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

  function chooseRoute(chosen: RouteOption | null) {
    setRoute(chosen);
    update({ lines: chosen?.lines ?? [] });
  }

  function switchMode() {
    setByHand(!byHand);
    chooseRoute(null);
  }

  function setLeaveFrom(leaveFrom: string) {
    update({ leaveFrom, leaveUntil: addHalfHour(leaveFrom) });
  }

  async function save() {
    const commute = { ...draft, name: draft.name.trim() || suggestName(draft) };
    const problem = findProblem(commute);
    if (problem) {
      setError(problem);
      return;
    }
    setSaving(true);
    try {
      await addCommute(commute);
      close();
    } catch (error) {
      setError(`Couldn’t save. ${explainError(error)}`);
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

      <Segments
        options={[
          { value: "plan", label: "Plan a trip" },
          { value: "lines", label: "Choose lines" },
        ]}
        value={byHand ? "lines" : "plan"}
        disabled={saving}
        onChange={switchMode}
      />

      {byHand ? (
        <LinePicker
          lines={draft.lines}
          onChange={(lines) => update({ lines })}
        />
      ) : (
        <TripPlanner
          leaveFrom={draft.leaveFrom}
          onLeaveFromChange={setLeaveFrom}
          route={route}
          onRouteChange={chooseRoute}
        />
      )}

      {(byHand || route) && (
        <>
          <Text style={styles.heading}>Days</Text>
          <DayPicker
            days={draft.days}
            onToggle={(day) => update({ days: toggle(draft.days, day) })}
          />

          <Text style={styles.heading}>When you leave</Text>
          <View style={[shared.card, styles.times]}>
            {byHand && (
              <TimeRow
                label="Earliest"
                value={draft.leaveFrom}
                onChange={setLeaveFrom}
              />
            )}
            <TimeRow
              label="Latest"
              value={draft.leaveUntil}
              onChange={(leaveUntil) => update({ leaveUntil })}
            />
          </View>

          <Text style={styles.heading}>Name</Text>
          <TextInput
            accessibilityLabel="Name"
            value={draft.name}
            onChangeText={(name) => update({ name })}
            placeholder={suggestName(draft) || "To work"}
            placeholderTextColor={colors.mutedText}
            maxLength={MAX_NAME_LENGTH}
            returnKeyType="done"
            style={styles.input}
          />

          {error && (
            <Text accessibilityRole="alert" style={styles.error}>
              {error}
            </Text>
          )}
          <View style={styles.save}>
            <Button
              title={saving ? "Saving…" : "Save commute"}
              variant="filled"
              disabled={saving}
              onPress={save}
            />
          </View>
        </>
      )}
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

/** Uses the last stop, not the address searched for, because the name is saved. */
function suggestName({ lines }: NewCommute): string {
  const stop = lines.at(-1)?.to;
  return stop ? `To ${stop}`.slice(0, MAX_NAME_LENGTH) : "";
}

/** Adds 30 minutes to a time such as "07:45", without passing midnight. */
function addHalfHour(time: string): string {
  const [hours, minutes] = time.split(":").map(Number);
  const total = Math.min(hours * 60 + minutes + 30, 23 * 60 + 59);
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${pad(Math.floor(total / 60))}:${pad(total % 60)}`;
}

function findProblem(commute: NewCommute): string | null {
  if (commute.lines.length === 0) return "Choose at least one line.";
  if (commute.days.length === 0) return "Choose at least one day.";
  if (commute.leaveUntil <= commute.leaveFrom) {
    return "The latest time must be after the earliest time.";
  }
  if (!commute.name) return "Give this commute a name.";
  return null;
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.background },
  content: {
    width: "100%",
    maxWidth: 600,
    alignSelf: "center",
    padding: 20,
    paddingBottom: 40,
    gap: 12,
  },
  heading: { ...StyleSheet.flatten(shared.heading), marginTop: 12 },
  input: {
    padding: 16,
    borderRadius: 20,
    fontSize: 17,
    color: colors.text,
    backgroundColor: colors.card,
  },
  times: { paddingVertical: 4 },
  save: { marginTop: 12 },
  error: { fontSize: 16, fontWeight: "600", color: colors.problem },
});
