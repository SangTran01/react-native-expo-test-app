import type { Commute, CommuteReport } from "@/commutes/types";

/** A made-up delay on a commute, with times counted from its start. */
export type Demo = {
  /** A copy of the commute that leaves in a few minutes. */
  commute: Commute;
  endsAfterSeconds: number;
  /** Whether notifications come with it. */
  sendsNotifications: boolean;
  steps: DemoStep[];
};

export type DemoStep = {
  afterSeconds: number;
  /** What is going on, for people who watch. */
  caption: string;
  report: CommuteReport;
};
