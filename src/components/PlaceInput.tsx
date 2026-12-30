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

const MIN_LENGTH = 3;

type Props = {
  label: string;
  placeholder: string;
  place: Place | null;
  onChange: (place: Place | null) => void;
  offerCurrentLocation?: boolean;
};

/** A text field that suggests places while typing. */
export function PlaceInput({
  label,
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
        <Text style={styles.label}>{label}</Text>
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

      {offerCurrentLocation && !place && !query && (
        <Pressable
          accessibilityRole="button"
          disabled={locating}
          onPress={chooseCurrentLocation}
          style={styles.suggestion}
        >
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
      {isSearching && results?.length === 0 && (
        <Text style={[styles.suggestion, styles.detail]}>
          No places found near Toronto.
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
  row: { flexDirection: "row", alignItems: "center", minHeight: 56 },
  label: { width: 56, fontSize: 17, color: colors.mutedText },
  input: { flex: 1, paddingVertical: 14, fontSize: 17, color: colors.text },
  suggestion: {
    minHeight: 48,
    justifyContent: "center",
    paddingVertical: 8,
    marginLeft: 56,
    borderTopWidth: StyleSheet.hairlineWidth,
    borderTopColor: colors.border,
  },
  pressed: { opacity: 0.6 },
  action: { fontSize: 17, fontWeight: "600", color: colors.accent },
  name: { fontSize: 17, color: colors.text },
  detail: { fontSize: 15, color: colors.mutedText },
  error: { fontSize: 15, color: colors.problem },
});
