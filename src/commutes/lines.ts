import type { CommuteLine, Direction } from "./types";

export type Line = {
  id: string;
  name: string;
  directions: Direction[];
  /** False until the server has live data for this line. */
  hasLiveData: boolean;
};

const northSouth: Direction[] = ["northbound", "southbound"];
const eastWest: Direction[] = ["eastbound", "westbound"];

function ttc(route: string, name: string, directions: Direction[]): Line {
  return { id: `ttc-${route}`, name, directions, hasLiveData: true };
}

function go(id: string, name: string): Line {
  return { id: `go-${id}`, name, directions: [], hasLiveData: false };
}

/** Must match LineCatalog.cs on the server. */
export const lineGroups: { name: string; lines: Line[] }[] = [
  {
    name: "TTC subway and LRT",
    lines: [
      ttc("1", "Line 1", northSouth),
      ttc("2", "Line 2", eastWest),
      ttc("4", "Line 4", eastWest),
      ttc("5", "Line 5", eastWest),
      ttc("6", "Line 6", eastWest),
    ],
  },
  {
    name: "TTC streetcars",
    lines: [
      ttc("501", "501 Queen", eastWest),
      ttc("503", "503 Kingston Rd", eastWest),
      ttc("504", "504 King", eastWest),
      ttc("505", "505 Dundas", eastWest),
      ttc("506", "506 Carlton", eastWest),
      ttc("507", "507 Long Branch", eastWest),
      ttc("509", "509 Harbourfront", eastWest),
      ttc("510", "510 Spadina", northSouth),
      ttc("511", "511 Bathurst", northSouth),
      ttc("512", "512 St Clair", eastWest),
    ],
  },
  {
    name: "GO Transit (status coming later)",
    lines: [
      go("lakeshore-west", "Lakeshore West GO"),
      go("lakeshore-east", "Lakeshore East GO"),
      go("milton", "Milton GO"),
      go("kitchener", "Kitchener GO"),
      go("barrie", "Barrie GO"),
      go("richmond-hill", "Richmond Hill GO"),
      go("stouffville", "Stouffville GO"),
    ],
  },
];

const linesById = new Map(
  lineGroups.flatMap((group) => group.lines.map((line) => [line.id, line])),
);

export function getLine(id: string): Line | undefined {
  return linesById.get(id);
}

/** Formats a line as "510 Spadina northbound", or "Line 2" for both directions. */
export function formatLine({ id, direction }: CommuteLine): string {
  const name = getLine(id)?.name ?? id;
  return direction ? `${name} ${direction}` : name;
}
