import type { CommuteLine, Direction } from "./types";

export type Line = {
  id: string;
  name: string;
  directions: Direction[];
};

const northSouth: Direction[] = ["northbound", "southbound"];
const eastWest: Direction[] = ["eastbound", "westbound"];

function ttc(route: string, name: string, directions: Direction[]): Line {
  return { id: `ttc-${route}`, name, directions };
}

function go(id: string, name: string): Line {
  return { id: `go-${id}`, name, directions: [] };
}

/** The lines people can choose by hand. Must match LineCatalog.cs on the server. */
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
    name: "GO trains",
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

/** Whether the server can check this line. Other agencies aren't supported. */
export function hasLiveData({ id }: Pick<CommuteLine, "id">): boolean {
  return id.startsWith("ttc-") || isGo({ id });
}

export function isGo({ id }: Pick<CommuteLine, "id">): boolean {
  return id.startsWith("go-") || id.startsWith("other-go-transit-");
}

const LIGHT_RAIL = /^ttc-(5|6|5\d\d|301|304|305|306|310)$/;

/** Names the icon for a line. Night streetcars are numbered among the buses. */
export function getLineIcon({ id }: Pick<CommuteLine, "id">) {
  if (/^ttc-[124]$/.test(id)) return "subway";
  if (LIGHT_RAIL.test(id)) return "lightRail";
  return id.startsWith("go-") ? "train" : "bus";
}

/** Says where to get on, such as "Wait at Spadina Ave at Dundas St West". */
export function formatBoarding({
  id,
  from,
}: Pick<CommuteLine, "id" | "from">): string | null {
  if (!from) return null;
  const hasStations = /^ttc-[1-6]$/.test(id) || id.startsWith("go-");
  return `${hasStations ? "Get on at" : "Wait at"} ${from}`;
}

/** Formats a line as "510 Spadina northbound", or "Line 2" for both directions. */
export function formatLine({
  name,
  direction,
}: Pick<CommuteLine, "name" | "direction">): string {
  return direction ? `${name} ${direction}` : name;
}
