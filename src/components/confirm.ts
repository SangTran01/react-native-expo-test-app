import { Alert, Platform } from "react-native";

/** Asks before doing something that can't be undone. */
export function confirmDelete(message: string, onConfirm: () => void) {
  if (Platform.OS === "web") {
    // Alert does nothing on web.
    if (window.confirm(message)) onConfirm();
    return;
  }
  Alert.alert(message, undefined, [
    { text: "Cancel", style: "cancel" },
    { text: "Delete", style: "destructive", onPress: onConfirm },
  ]);
}
