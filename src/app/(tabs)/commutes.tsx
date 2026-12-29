import { useCommutes } from "@/commutes/CommutesContext";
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
    </Screen>
  );
}
