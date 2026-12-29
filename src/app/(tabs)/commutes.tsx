import { router } from "expo-router";

import { useCommutes } from "@/commutes/CommutesContext";
import { Button } from "@/components/Button";
import { CommuteCard } from "@/components/CommuteCard";
import { Screen } from "@/components/Screen";

export default function CommutesScreen() {
  const { commutes, setEnabled } = useCommutes();

  return (
    <Screen title="Commutes">
      {commutes.map((commute) => (
        <CommuteCard
          key={commute.id}
          commute={commute}
          onEnabledChange={(enabled) => setEnabled(commute.id, enabled)}
        />
      ))}
      <Button title="Add commute" onPress={() => router.push("/add-commute")} />
    </Screen>
  );
}
