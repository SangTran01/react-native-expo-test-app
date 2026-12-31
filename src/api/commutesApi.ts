import type { Commute, CommuteReport, NewCommute } from "@/commutes/types";

import { send } from "./client";

export async function listCommutes(): Promise<Commute[]> {
  const response = await send("GET", "/commutes");
  return response.json();
}

export async function createCommute(commute: NewCommute): Promise<Commute> {
  const response = await send("POST", "/commutes", commute);
  return response.json();
}

export async function replaceCommute({
  id,
  ...rest
}: Commute): Promise<Commute> {
  const response = await send("PUT", `/commutes/${id}`, rest);
  return response.json();
}

export async function getReport(id: string): Promise<CommuteReport> {
  const response = await send("GET", `/commutes/${id}/report`);
  return response.json();
}

/** Says that someone left for a trip, so that they aren't told when to leave any more. */
export async function saveDeparture(
  id: string,
  arriveAt: string,
  leftAt: number,
): Promise<void> {
  await send("PUT", `/commutes/${id}/departure`, {
    arriveAt,
    leftAt: new Date(leftAt).toISOString(),
  });
}

export async function deleteDeparture(id: string): Promise<void> {
  await send("DELETE", `/commutes/${id}/departure`);
}

export async function deleteCommute(id: string): Promise<void> {
  await send("DELETE", `/commutes/${id}`);
}
