import { useCommutes } from "@/commutes/CommutesContext";
import { CommuteForm } from "@/components/CommuteForm";

export default function AddCommuteScreen() {
  const { addCommute } = useCommutes();
  return <CommuteForm onSave={addCommute} />;
}
