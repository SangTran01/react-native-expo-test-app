/** A notification this device was sent. Times are in UTC. */
export type SentAlert = {
  sentAt: string;
  commuteName: string;
  title: string;
  body: string;
  isReminder: boolean;
  /** Before the usual time to leave. Negative if after, and null if unknown. */
  minutesBefore: number | null;
  problems: SentProblem[];
};

export type SentProblem = {
  lineName: string;
  /** Who runs the line, such as "the TTC". */
  agency: string;
  summary: string;
  startedAt: string;
  /** Null while the problem is still going on. */
  clearedAt: string | null;
  /** What the agency has said about it, oldest first. */
  updates: { at: string; text: string }[];
};
