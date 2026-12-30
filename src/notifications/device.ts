import Constants from "expo-constants";
import * as Notifications from "expo-notifications";

export const isSupported = true;

/** What the server attaches to a notification. */
export type TapData = { sentAt?: unknown; hasProblems?: unknown };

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

/**
 * Calls the listener with the notification's data when one is tapped, including
 * the one that opened the app, until the returned function is called.
 */
export function onTap(listener: (data: TapData) => void): () => void {
  function handle({ notification }: Notifications.NotificationResponse) {
    // Otherwise the same tap would be handled again.
    Notifications.clearLastNotificationResponse();
    listener(notification.request.content.data ?? {});
  }

  const opened = Notifications.getLastNotificationResponse();
  if (opened) handle(opened);
  const subscription =
    Notifications.addNotificationResponseReceivedListener(handle);
  return () => subscription.remove();
}
