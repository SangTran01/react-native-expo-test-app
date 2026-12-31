import { StyleSheet } from "react-native";

export const colors = {
  background: "#eef4f0",
  card: "#ffffff",
  text: "#10201a",
  mutedText: "#55655e",
  border: "#dce6e0",
  accent: "#0f5c48",
  accentSoft: "#dff0e7",
  highlight: "#d3f26a",
  ok: "#0f5c48",
  okDark: "#0a4133",
  problem: "#b23c08",
  problemDark: "#8a2c04",
  problemSoft: "#fdebe0",
  late: "#8a5a00",
  lateDark: "#6b4500",
  lateSoft: "#fbf0d6",
  unknown: "#3f4a5f",
  unknownDark: "#2c3547",
  unknownSoft: "#e8ebf1",
  onStatus: "#ffffff",
};

/** Styles that several components share. */
export const shared = StyleSheet.create({
  card: {
    padding: 16,
    borderRadius: 24,
    backgroundColor: colors.card,
    boxShadow: "0 4px 16px rgba(16, 32, 26, 0.06)",
  },
  heading: {
    marginTop: 8,
    fontSize: 19,
    fontWeight: "700",
    color: colors.text,
  },
  message: { fontSize: 17, lineHeight: 24, color: colors.text },
  note: { fontSize: 14, lineHeight: 20, color: colors.mutedText },
});
