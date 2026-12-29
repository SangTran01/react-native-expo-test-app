import * as SecureStore from "expo-secure-store";

/** Keeps values in the iOS Keychain or Android's encrypted storage. */
export const secretStorage = {
  get: (key: string) => SecureStore.getItemAsync(key),
  set: (key: string, value: string) => SecureStore.setItemAsync(key, value),
};
