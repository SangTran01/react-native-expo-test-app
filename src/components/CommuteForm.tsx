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
import { formatTime } from "@/commutes/format";
import { addMinutes, moveWith, toMinutes } from "@/commutes/time";
import type { Commute, NewCommute } from "@/commutes/types";
import { colors, shared } from "@/theme";
import type { RouteOption, TripTime } from "@/trips/types";

import { Button } from "./Button";
import { DayPicker } from "./DayPicker";
import { LinePicker } from "./LinePicker";
import { ReminderPicker } from "./ReminderPicker";
import { SavedRoute } from "./SavedRoute";
import { Segments } from "./Segments";
import { TimeRow } from "./TimeRow";
import { TripPlanner } from "./TripPlanner";

const MAX_NAME_LENGTH = 40;
const DEFAULT_REMINDER = 10;

const newCommute: NewCommute = {
  name: "",
  lines: [],
  days: [1, 2, 3, 4, 5],
  leaveFrom: "07:45",
  leaveUntil: "08:15",
  arrival: null,
  remindMinutes: DEFAULT_REMINDER,
};

type Props = {
  /** The commute to edit, or nothing to add one. */
  commute?: Commute;
  onSave: (commute: NewCommute) => Promise<void>;
};

export function CommuteForm({ commute, onSave }: Props) {
  // "saved" keeps the route a commute already has.
  const [source, setSource] = useState<"saved" | "plan" | "lines">(
    commute ? "saved" : "plan",
  );
  const [when, setWhen] = useState<TripTime>({ kind: "arrive", time: "09:00" });
  const [route, setRoute] = useState<RouteOption | null>(null);
  const [draft, setDraft] = useState<NewCommute>(() =>
    commute ? toDraft(commute) : newCommute,
  );
  // How long after the earliest time the latest one is. Kept when the earliest changes.
  const [windowMinutes, setWindowMinutes] = useState(
    () => toMinutes(draft.leaveUntil) - toMinutes(draft.leaveFrom),
  );
  /** The draft from before its route was cleared, to go back to. */
  const [kept, setKept] = useState<NewCommute | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const suggestedName = suggestName(draft);
  const arriveByMoved =
    source === "saved" &&
    !!draft.arrival &&
    draft.arrival.arriveBy !== commute?.arrival?.arriveBy;

  function update(changes: Partial<NewCommute>) {
    setDraft((current) => ({ ...current, ...changes }));
    setError(null);
  }

  function chooseRoute(chosen: RouteOption | null) {
    setRoute(chosen);
    update({ lines: chosen?.lines ?? [], arrival: chosen?.arrival ?? null });
    const leaveAt =
      chosen?.leaveAt ?? (when.kind === "leave" ? when.time : null);
    if (chosen && leaveAt) setLeaveFrom(leaveAt);
  }

  function changeWhen(changed: TripTime) {
    setWhen(changed);
    if (changed.kind !== when.kind) suggestReminder(changed.kind);
  }

  /** Saying when to arrive is a request to be told when to leave. */
  function suggestReminder(kind: TripTime["kind"]) {
    setDraft((current) => ({
      ...current,
      remindMinutes:
        kind === "arrive"
          ? (current.remindMinutes ?? DEFAULT_REMINDER)
          : (commute?.remindMinutes ?? null),
    }));
  }

  function switchSource(changed: "plan" | "lines") {
    setSource(changed);
    chooseRoute(null);
    suggestReminder(changed === "plan" ? when.kind : "leave");
  }

  /** Starts choosing another route for a saved commute. */
  function replaceRoute(changed: TripTime) {
    setKept(draft);
    setWhen(changed);
    const sameKind = changed.kind === getTripTime(draft).kind;
    if (sameKind && draft.lines.every((line) => !line.from)) {
      // Chosen by hand, so leave them selected to be adjusted.
      setSource("lines");
      return;
    }
    setSource("plan");
    update({ lines: [], arrival: null });
    if (!sameKind) suggestReminder(changed.kind);
  }

  function keepRoute() {
    if (!kept) return;
    const { name, days } = draft;
    setDraft({ ...kept, name, days });
    setWindowMinutes(toMinutes(kept.leaveUntil) - toMinutes(kept.leaveFrom));
    setKept(null);
    setRoute(null);
    setSource("saved");
    setError(null);
  }

  function setLeaveFrom(leaveFrom: string) {
    update({ leaveFrom, leaveUntil: addMinutes(leaveFrom, windowMinutes) });
  }

  function setLeaveUntil(leaveUntil: string) {
    update({ leaveUntil });
    const minutes = toMinutes(leaveUntil) - toMinutes(draft.leaveFrom);
    if (minutes > 0) setWindowMinutes(minutes);
  }

  function setArriveBy(arriveBy: string) {
    if (!draft.arrival) return;
    setLeaveFrom(moveWith(draft.leaveFrom, draft.arrival.arriveBy, arriveBy));
    update({ arrival: { ...draft.arrival, arriveBy } });
  }

  function setArrivalInstead() {
    if (commute?.arrival) {
      setLeaveFrom(commute.leaveFrom);
      update({ arrival: commute.arrival });
    } else {
      replaceRoute({ kind: "arrive", time: addMinutes(draft.leaveUntil, 30) });
    }
  }

  async function save() {
    const changed = { ...draft, name: draft.name.trim() || suggestedName };
    const problem = findProblem(changed);
    if (problem) {
      setError(problem);
      return;
    }
    setSaving(true);
    try {
      await onSave(changed);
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
          headerLeft: () => (
            <HeaderButton
              title="Cancel"
              color={colors.accent}
              onPress={close}
            />
          ),
        }}
      />

      {source === "saved" ? (
        <SavedRoute
          lines={draft.lines}
          onChange={() => replaceRoute(getTripTime(draft))}
        />
      ) : (
        <>
          <Segments
            options={[
              { value: "plan", label: "Plan a trip" },
              { value: "lines", label: "Choose lines" },
            ]}
            value={source}
            disabled={saving}
            onChange={switchSource}
          />
          {kept && <Button title="Keep the route I had" onPress={keepRoute} />}
          {kept && source === "plan" && (
            <Text style={shared.note}>
              Enter your start and destination again. They aren’t saved with
              your commute.
            </Text>
          )}
        </>
      )}

      {source === "lines" && (
        <LinePicker
          lines={draft.lines}
          onChange={(lines) => update({ lines })}
        />
      )}
      {source === "plan" && (
        <TripPlanner
          when={when}
          onWhenChange={changeWhen}
          route={route}
          onRouteChange={chooseRoute}
        />
      )}

      {(source !== "plan" || route) && (
        <>
          <Text style={styles.heading}>Days</Text>
          <DayPicker
            days={draft.days}
            onToggle={(day) => update({ days: toggle(draft.days, day) })}
          />

          {source === "saved" && draft.arrival && (
            <>
              <Text style={styles.heading}>When you arrive</Text>
              <View style={[shared.card, styles.times]}>
                <TimeRow
                  label="Arrive by"
                  value={draft.arrival.arriveBy}
                  onChange={setArriveBy}
                />
                <Text style={styles.usual}>
                  Usually leave by {formatTime(draft.leaveFrom)}
                </Text>
                <Button
                  title="Set when to leave instead"
                  variant="plain"
                  onPress={() => update({ arrival: null })}
                />
              </View>
              {arriveByMoved && (
                <Text style={shared.note}>
                  The time to leave moved by the same amount. If service is
                  different at that time of day, change the route to check the
                  timetable.
                </Text>
              )}
            </>
          )}

          {!draft.arrival && (
            <>
              <Text style={styles.heading}>When you leave</Text>
              <View style={[shared.card, styles.times]}>
                {source !== "plan" && (
                  <TimeRow
                    label="Earliest"
                    value={draft.leaveFrom}
                    onChange={setLeaveFrom}
                  />
                )}
                <TimeRow
                  label="Latest"
                  value={draft.leaveUntil}
                  onChange={setLeaveUntil}
                />
                {source === "saved" && (
                  <Button
                    title="Set when to arrive instead"
                    variant="plain"
                    onPress={setArrivalInstead}
                  />
                )}
              </View>
            </>
          )}

          <Text style={styles.heading}>Remind me to leave</Text>
          <ReminderPicker
            minutes={draft.remindMinutes}
            onChange={(remindMinutes) => update({ remindMinutes })}
          />

          <Text style={styles.heading}>Name</Text>
          <TextInput
            accessibilityLabel="Name"
            value={draft.name}
            onChangeText={(name) => update({ name })}
            placeholder={suggestedName || "To work"}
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
              title={
                saving ? "Saving…" : commute ? "Save changes" : "Save commute"
              }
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

/** Leaves out a suggested name, so that it changes if the route does. */
function toDraft({ id: _id, enabled: _enabled, ...draft }: Commute) {
  return draft.name === suggestName(draft) ? { ...draft, name: "" } : draft;
}

function getTripTime({ arrival, leaveFrom }: NewCommute): TripTime {
  return arrival
    ? { kind: "arrive", time: arrival.arriveBy }
    : { kind: "leave", time: leaveFrom };
}

function toggle<T>(items: T[], item: T): T[] {
  return items.includes(item)
    ? items.filter((other) => other !== item)
    : [...items, item];
}

/** Uses the last stop, not the address searched for, because the name is saved. */
function suggestName({ lines }: Pick<NewCommute, "lines">): string {
  const stop = lines.at(-1)?.to;
  return stop ? `To ${stop}`.slice(0, MAX_NAME_LENGTH) : "";
}

function findProblem(commute: NewCommute): string | null {
  if (commute.lines.length === 0) return "Choose at least one line.";
  if (commute.days.length === 0) return "Choose at least one day.";
  if (commute.arrival && commute.arrival.arriveBy <= commute.leaveFrom) {
    return "Trips that pass midnight can’t be planned by when you arrive. Set when to leave instead.";
  }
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
  usual: { marginLeft: 48, fontSize: 15, color: colors.mutedText },
  save: { marginTop: 12 },
  error: { fontSize: 16, fontWeight: "600", color: colors.problem },
});
