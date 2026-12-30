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

export async function deleteCommute(id: string): Promise<void> {
  await send("DELETE", `/commutes/${id}`);
}
