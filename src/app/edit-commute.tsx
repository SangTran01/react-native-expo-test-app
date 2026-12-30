import { Redirect, useLocalSearchParams } from "expo-router";

import { useCommutes } from "@/commutes/CommutesContext";
import { CommuteForm } from "@/components/CommuteForm";
import { LoadingOrError } from "@/components/LoadingOrError";
import { Screen } from "@/components/Screen";

export default function EditCommuteScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { isReady, loadError, reload, commutes, updateCommute } = useCommutes();
  const commute = commutes.find((item) => item.id === id);

  if (!isReady) {
    return (
      <Screen title="Edit commute">
        <LoadingOrError
          error={loadError}
          message="Couldn’t load your commutes."
          onRetry={reload}
        />
      </Screen>
    );
  }
  if (!commute) return <Redirect href="/commutes" />;

  return (
    <CommuteForm
      commute={commute}
      onSave={(changes) => updateCommute({ ...commute, ...changes })}
    />
  );
}
