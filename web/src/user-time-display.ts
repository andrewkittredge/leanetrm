import { displayExactInstant } from "./market-view.js";
import { displayPaymentDate } from "./payment-date.js";

// Retain the wire instant separately from its label so changing a display preference
// can reformat existing results without rereading business data or rebuilding forms.
export function setUserTime<T extends HTMLElement>(
  node: T,
  value: string,
  zone: string,
  before = "",
  after = "",
): T {
  node.dataset.userInstant = value;
  node.dataset.timeBefore = before;
  node.dataset.timeAfter = after;
  node.textContent = before + displayExactInstant(value, zone) + after;
  return node;
}
export function userTime(value: string, zone: string, before = "", after = "") {
  const node = document.createElement("time");
  node.dateTime = value;
  return setUserTime(node, value, zone, before, after);
}
export function valueDate(
  value: string,
  timing: "Instant" | "UtcPaymentDay",
  zone: string,
) {
  if (timing === "UtcPaymentDay") return displayPaymentDate(value);
  if (timing === "Instant") return userTime(value, zone);
  throw Error(
    "The value date is missing its timing convention. Refresh the preview.",
  );
}
export function userZone(zone: string) {
  const node = document.createElement("span");
  node.dataset.userTimeZone = "";
  node.textContent = zone;
  return node;
}
export function refreshUserTimes(root: ParentNode, zone: string) {
  for (const node of root.querySelectorAll<HTMLElement>(
    "[data-user-time-ticket]",
  ))
    node.dispatchEvent(new Event("user-time-change"));
  for (const node of root.querySelectorAll<HTMLElement>(
    "[data-user-time-zone]",
  ))
    node.textContent = zone;
  for (const node of root.querySelectorAll<HTMLElement>(
    "[data-user-time-input],[data-user-time-evidence]",
  ))
    node.dispatchEvent(new Event("user-time-change"));
  const tables = new Set<HTMLElement>();
  for (const node of root.querySelectorAll<HTMLElement>(
    "[data-user-instant]",
  )) {
    setUserTime(
      node,
      node.dataset.userInstant!,
      zone,
      node.dataset.timeBefore,
      node.dataset.timeAfter,
    );
    const table = node.closest<HTMLElement>("[data-time-table]");
    if (table) tables.add(table);
  }
  // Filtering and exports must use the same labels that are now visible.
  for (const table of tables)
    table.dispatchEvent(new Event("user-time-change"));
}
