import Constants from "expo-constants";
import * as Notifications from "expo-notifications";

export const isSupported = true;

// Without this, notifications that arrive while the app is open are not shown.
Notifications.setNotificationHandler({
  handleNotification: async () => ({
    shouldShowBanner: true,
    shouldShowList: true,
    shouldPlaySound: true,
    shouldSetBadge: false,
  }),
});

export async function isAllowed(): Promise<boolean> {
  const { granted } = await Notifications.getPermissionsAsync();
  return granted;
}

/** Asks for permission. The system asks only once, and then repeats the first answer. */
export async function askPermission(): Promise<boolean> {
  const { granted } = await Notifications.requestPermissionsAsync();
  return granted;
}

export async function getPushToken(): Promise<string> {
  const { data } = await Notifications.getExpoPushTokenAsync({
    projectId: Constants.expoConfig?.extra?.eas?.projectId,
  });
  return data;
}

/** Calls the listener when a notification is tapped, until the returned function is called. */
export function onTap(listener: () => void): () => void {
  const subscription =
    Notifications.addNotificationResponseReceivedListener(listener);
  return () => subscription.remove();
}
