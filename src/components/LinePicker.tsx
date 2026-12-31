import { StyleSheet, Text, View } from "react-native";

import { capitalize } from "@/commutes/format";
import { lineGroups, type Line } from "@/commutes/lines";
import type { CommuteLine, Direction } from "@/commutes/types";
import { shared } from "@/theme";

import { Chip } from "./Chip";

type Props = {
  lines: CommuteLine[];
  onChange: (lines: CommuteLine[]) => void;
};

/** Chooses whole lines by hand, for trips the planner doesn't suggest. */
export function LinePicker({ lines, onChange }: Props) {
  function toggle({ id, name }: Line) {
    const others = lines.filter((line) => line.id !== id);
    const wasSelected = others.length < lines.length;
    onChange(
      wasSelected
        ? others
        : [
            ...lines,
            {
              id,
              name,
              direction: null,
              from: null,
              to: null,
              via: null,
              stopIds: [],
              ride: null,
            },
          ],
    );
  }

  function setDirection(id: string, direction: Direction | null) {
    onChange(
      lines.map((line) => (line.id === id ? { ...line, direction } : line)),
    );
  }

  return lineGroups.map((group) => (
    <View key={group.name} style={styles.section}>
      <Text style={shared.heading}>{group.name}</Text>
      <View style={styles.chips}>
        {group.lines.map((line) => (
          <Chip
            key={line.id}
            label={line.name}
            selected={lines.some((item) => item.id === line.id)}
            onPress={() => toggle(line)}
          />
        ))}
      </View>
      {group.lines.map(({ id, name, directions }) => {
        const selected = lines.find((line) => line.id === id);
        if (!selected || directions.length === 0) return null;
        return (
          <View key={id} style={styles.section}>
            <Text style={shared.heading}>{name} direction</Text>
            <View style={styles.chips}>
              {[...directions, null].map((option) => (
                <Chip
                  key={option}
                  label={option ? capitalize(option) : "Both"}
                  selected={selected.direction === option}
                  onPress={() => setDirection(id, option)}
                />
              ))}
            </View>
          </View>
        );
      })}
    </View>
  ));
}

const styles = StyleSheet.create({
  section: { gap: 12, marginBottom: 8 },
  chips: { flexDirection: "row", flexWrap: "wrap", gap: 8 },
});
