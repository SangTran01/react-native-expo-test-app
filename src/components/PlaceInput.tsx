import { useState } from "react";
import {
  ActivityIndicator,
  Keyboard,
  Pressable,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";

import { findPlaces } from "@/api/tripsApi";
import { colors } from "@/theme";
import { getCurrentPlace } from "@/trips/currentPlace";
import type { Place } from "@/trips/types";
import { useSearch } from "@/trips/useSearch";

import { Icon, IconCircle, type IconName } from "./Icon";

const MIN_LENGTH = 3;

type Props = {
  label: string;
  icon: IconName;
  placeholder: string;
  place: Place | null;
  onChange: (place: Place | null) => void;
  offerCurrentLocation?: boolean;
};

/** A text field that suggests places while typing. */
export function PlaceInput({
  label,
  icon,
  placeholder,
  place,
  onChange,
  offerCurrentLocation,
}: Props) {
  const [text, setText] = useState("");
  const [locating, setLocating] = useState(false);
  const [locationError, setLocationError] = useState<string | null>(null);

  const query = text.trim();
  const isSearching = !place && query.length >= MIN_LENGTH;
  const { results, error } = useSearch(isSearching ? query : null, findPlaces);

  function choose(chosen: Place) {
    Keyboard.dismiss();
    setText("");
    setLocationError(null);
    onChange(chosen);
  }

  function edit(value: string) {
    setText(value);
    setLocationError(null);
    if (place) onChange(null);
  }

  async function chooseCurrentLocation() {
    setLocating(true);
    setLocationError(null);
    try {
      const current = await getCurrentPlace();
      if (current) choose(current);
      else {
        setLocationError(
          "Location is turned off for this app. Turn it on in Settings, or type an address.",
        );
      }
    } catch {
      setLocationError("Couldn’t find your location. Type an address instead.");
    } finally {
      setLocating(false);
    }
  }

  return (
    <View>
      <View style={styles.row}>
        <IconCircle name={icon} size={18} diameter={36} />
        <View style={styles.field}>
          <Text aria-hidden style={styles.label}>
            {label}
          </Text>
          <TextInput
            accessibilityLabel={label}
            value={place?.name ?? text}
            onChangeText={edit}
            placeholder={placeholder}
            placeholderTextColor={colors.mutedText}
            autoCorrect={false}
            maxLength={100}
            returnKeyType="done"
            selectTextOnFocus
            style={styles.input}
          />
        </View>
      </View>

      {offerCurrentLocation && !place && !query && (
        <Pressable
          accessibilityRole="button"
          disabled={locating}
          onPress={chooseCurrentLocation}
          style={[styles.suggestion, styles.current]}
        >
          <Icon name="location" size={16} />
          <Text style={styles.action}>
            {locating ? "Finding your location…" : "Use my current location"}
          </Text>
        </Pressable>
      )}
      {isSearching && !results && !error && (
        <ActivityIndicator
          accessibilityLabel="Searching"
          color={colors.accent}
          style={styles.suggestion}
        />
      )}
      {isSearching &&
        results?.map((result) => (
          <Pressable
            key={`${result.lat},${result.lon}`}
            accessibilityRole="button"
            onPress={() => choose(result)}
            style={({ pressed }) => [
              styles.suggestion,
              pressed && styles.pressed,
            ]}
          >
            <Text style={styles.name}>{result.name}</Text>
            {!!result.detail && (
              <Text style={styles.detail}>{result.detail}</Text>
            )}
          </Pressable>
        ))}
      {isSearching && results && (
        <Text style={[styles.suggestion, styles.hint]}>
          {results.length === 0 && "No places found near Toronto. "}
          Can’t find a business? Try its street address.
        </Text>
      )}
      {(locationError ?? (isSearching && error)) && (
        <Text
          accessibilityRole="alert"
          style={[styles.suggestion, styles.error]}
        >
          {locationError ?? `Couldn’t search. ${error}`}
        </Text>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  row: { flexDirection: "row", alignItems: "center", gap: 12, minHeight: 68 },
  field: { flex: 1, paddingTop: 10 },
  label: { fontSize: 13, fontWeight: "500", color: colors.mutedText },
  input: {
    paddingTop: 4,
    paddingBottom: 12,
    fontSize: 17,
    fontWeight: "500",
    color: colors.text,
  },
  suggestion: {
    minHeight: 48,
    justifyContent: "center",
    paddingVertical: 8,
    marginLeft: 48,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.border,
  },
  current: {
    flexDirection: "row",
    alignItems: "center",
    justifyContent: "flex-start",
    gap: 8,
  },
  pressed: { opacity: 0.6 },
  action: { fontSize: 17, fontWeight: "600", color: colors.accent },
  name: { fontSize: 17, color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  hint: { fontSize: 14, lineHeight: 20, color: colors.mutedText },
  error: { fontSize: 15, color: colors.problem },
});
