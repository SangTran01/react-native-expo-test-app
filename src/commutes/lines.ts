export type Line = { id: string; name: string };

/** Must match LineCatalog.cs on the server. */
export const lineGroups: { agency: string; lines: Line[] }[] = [
  {
    agency: "TTC",
    lines: [
      { id: "ttc-1", name: "Line 1" },
      { id: "ttc-2", name: "Line 2" },
      { id: "ttc-4", name: "Line 4" },
      { id: "ttc-5", name: "Line 5" },
      { id: "ttc-6", name: "Line 6" },
    ],
  },
  {
    agency: "GO Transit",
    lines: [
      { id: "go-lakeshore-west", name: "Lakeshore West GO" },
      { id: "go-lakeshore-east", name: "Lakeshore East GO" },
      { id: "go-milton", name: "Milton GO" },
      { id: "go-kitchener", name: "Kitchener GO" },
      { id: "go-barrie", name: "Barrie GO" },
      { id: "go-richmond-hill", name: "Richmond Hill GO" },
      { id: "go-stouffville", name: "Stouffville GO" },
    ],
  },
];

const names = new Map(
  lineGroups.flatMap((group) =>
    group.lines.map((line) => [line.id, line.name] as const),
  ),
);

export function getLineName(id: string): string {
  return names.get(id) ?? id;
}
