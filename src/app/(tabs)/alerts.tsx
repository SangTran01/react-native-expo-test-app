import { router, useLocalSearchParams } from "expo-router";
import { Fragment, useState } from "react";
import { Text } from "react-native";

import { formatMoment, groupByDay } from "@/alerts/format";
import { useSentAlerts } from "@/alerts/useSentAlerts";
import { useCommutes } from "@/commutes/CommutesContext";
import { EmptyState } from "@/components/EmptyState";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";
import { SentAlertCard } from "@/components/SentAlertCard";
import { useNotifications } from "@/notifications/NotificationsContext";
import { shared } from "@/theme";

export default function AlertsScreen() {
  const { now } = useCommutes();
  const { isOn } = useNotifications();
  const { alerts, outdatedSince, error, retry } = useSentAlerts(now);

  // Set when a notification was tapped to get here.
  const { sentAt: tapped } = useLocalSearchParams<{ sentAt?: string }>();
  const [lastTapped, setLastTapped] = useState<string>();
  const [open, setOpen] = useState<string | null>(null);
  if (tapped !== lastTapped) {
    setLastTapped(tapped);
    setOpen(tapped ?? null);
  }

  if (!alerts) {
    return (
      <Screen title="Alerts">
        <LoadingOrError
          error={error}
          message="Couldn’t load your alerts."
          onRetry={retry}
        />
      </Screen>
    );
  }

  if (alerts.length === 0) {
    return (
      <Screen title="Alerts">
        {isOn === false ? (
          <EmptyState
            icon="bellOff"
            title="Notifications are off"
            message="Turn them on to hear about problems before you leave. They’ll be listed here too."
            action="Go to Commutes"
            onPress={() => router.navigate("/commutes")}
          />
        ) : (
          <EmptyState
            icon="bell"
            title="Nothing sent yet"
            message="You’ll only hear from us when something affects your commute, or when it’s time to leave."
          />
        )}
      </Screen>
    );
  }

  return (
    <Screen title="Alerts">
      {error && outdatedSince && (
        <Text accessibilityRole="alert" style={shared.note}>
          Couldn’t update. This is what we knew{" "}
          {formatMoment(outdatedSince, now)}.
        </Text>
      )}
      {groupByDay(alerts, now).map((day) => (
        <Fragment key={day.label}>
          <Text accessibilityRole="header" style={shared.heading}>
            {day.label}
          </Text>
          {day.alerts.map((alert) => (
            <SentAlertCard
              key={alert.sentAt}
              alert={alert}
              outdatedSince={outdatedSince}
              isOpen={alert.sentAt === open}
              onToggle={() =>
                setOpen(alert.sentAt === open ? null : alert.sentAt)
              }
            />
          ))}
        </Fragment>
      ))}
      <Text style={shared.note}>
        Shows the last 30 days. Contains information licensed under the Open
        Government Licence – Toronto.
      </Text>
    </Screen>
  );
}
