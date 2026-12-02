import { renderRegularTable } from "./regular-table.js";
import { displayInstant, displayName, publicText } from "./market-view.js";
import { guardedCsv, downloadCsv } from "./csv-export.js";
import { PendingCommand } from "./pending-command.js";
import type { Member } from "./access-log.js";

// Access reviews (D505): an access administrator confirms the accounts, their workspace access and roles exactly as
// read, and each confirmation is kept with its reviewer, instant and note.
export type AccessReviewSummary = {
  id: string;
  at: string;
  reviewer: string | null;
  reviewerLogin: string | null;
  note: string;
  accounts: number;
};
export type AccessReview = AccessReviewSummary & { members: Member[] };
type Api = <T>(path: string, body?: unknown) => Promise<T>;

// Refusals that prove nothing was recorded. Input and staleness are checked only once the request identity has
// recorded nothing, so they release even a confirmation whose earlier attempt was uncertain.
const definite = ["access_review_input", "access_review_stale"];
export function knownReviewRejection(code: string | undefined): boolean {
  return (
    !!code &&
    [
      ...definite,
      "access_review_conflict",
      "access_denied",
      "request_format",
      "request_too_large",
      "request_token",
    ].includes(code)
  );
}
export function releasesUncertain(code: string | undefined): boolean {
  return !!code && definite.includes(code);
}
export function reviewRows(
  reviews: AccessReviewSummary[],
  zone: string,
): string[][] {
  return reviews.map((r) => [
    displayInstant(r.at, zone, true),
    r.reviewer ?? "",
    String(r.accounts),
    r.note,
  ]);
}
export type Names = {
  role: (code: string) => string;
  kind: (code: string) => string;
};
export function reviewedMemberRows(
  review: AccessReview,
  names: Names,
): string[][] {
  return review.members.map((m) => [
    displayName(m.name),
    m.login,
    names.kind(m.kind),
    m.enabled ? "Active" : "Suspended",
    m.roles.map(names.role).join(", ") || "No roles",
  ]);
}
// The review, its reviewer and exact UTC instant head the file; each account keeps its exact login and role codes.
export function reviewCsv(review: AccessReview): string {
  return (
    guardedCsv([
      ["Access review"],
      ["Review", review.id],
      ["Confirmed at (UTC)", review.at],
      ["Confirmed by", review.reviewer ?? ""],
      ["Reviewer login", review.reviewerLogin ?? ""],
      ["Note", review.note],
      [],
    ]) +
    guardedCsv([
      ["Name", "Login", "Kind", "Workspace access", "Roles"],
      ...review.members.map((m) => [
        m.name,
        m.login,
        m.kind,
        m.enabled ? "Active" : "Suspended",
        m.roles.join(" "),
      ]),
    ])
  );
}

export function setupAccessReview(
  run: (work: () => Promise<void>) => Promise<void>,
  api: Api,
  busy: () => boolean,
  zone: () => string,
  profile: () => string,
  members: () => Member[] | undefined,
  names: Names,
  denied: () => void,
) {
  const get = <T extends HTMLElement = HTMLElement>(id: string) =>
    document.getElementById(id) as T;
  const pending = new PendingCommand(knownReviewRejection);
  const storageKey = () => `openetrm.admin.review.${profile()}`;
  let reviews: AccessReviewSummary[] | undefined,
    shown: AccessReview | undefined;
  // The request identity survives a reload, so a confirmation whose outcome is unknown is retried, never recorded twice.
  function store() {
    try {
      if (pending.command)
        sessionStorage.setItem(storageKey(), JSON.stringify(pending.command));
      else sessionStorage.removeItem(storageKey());
    } catch {
      /* Retained in memory for this visit. */
    }
  }
  function restore() {
    try {
      const stored = sessionStorage.getItem(storageKey());
      pending.command = stored
        ? { ...JSON.parse(stored), uncertain: true }
        : undefined;
    } catch {
      pending.clear();
    }
  }
  function render() {
    get("admin-review-pending").hidden = !pending.command;
    get("admin-review-export").hidden = !shown;
    if (!reviews) {
      get("admin-reviews").replaceChildren();
      get("admin-review-detail").replaceChildren();
      get("admin-review-shown").textContent = "";
      return;
    }
    const listed = reviews;
    renderRegularTable(
      get("admin-reviews"),
      "admin-reviews",
      profile(),
      ["Confirmed", "By", "Accounts", "Note"],
      reviewRows(listed, zone()),
      [2],
      busy,
      {
        onRowActivate: (index) => {
          if (!busy()) void run(() => open(listed[index].id));
        },
      },
    );
    if (shown) {
      get("admin-review-shown").textContent = publicText(
        `Review confirmed ${displayInstant(shown.at, zone(), true)} by ${shown.reviewer ?? "a former member"}.`,
      );
      renderRegularTable(
        get("admin-review-detail"),
        "admin-review-detail",
        profile(),
        ["Name", "Login", "Kind", "Workspace access", "Roles"],
        reviewedMemberRows(shown, names),
        [],
        busy,
      );
    } else {
      get("admin-review-detail").replaceChildren();
      get("admin-review-shown").textContent = "";
    }
  }
  // A refusal of access ends the whole administration view, as the directory's own reads do.
  async function read<T>(path: string) {
    try {
      return await api<T>(path);
    } catch (error) {
      if ((error as { code?: string }).code === "access_denied") denied();
      throw error;
    }
  }
  async function load() {
    reviews = undefined;
    shown = undefined;
    restore();
    render();
    reviews = (await read<{ reviews: AccessReviewSummary[] }>("admin/reviews"))
      .reviews;
    render();
  }
  async function open(id: string) {
    shown = undefined;
    render();
    shown = await read<AccessReview>(
      "admin/reviews?id=" + encodeURIComponent(id),
    );
    render();
  }
  async function send() {
    const command = pending.command,
      owner = profile();
    if (!command) return;
    const previouslyUncertain = pending.sending();
    store();
    let review: AccessReview;
    try {
      review = await api<AccessReview>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
    } catch (error) {
      if (owner !== profile() || pending.command !== command) throw error;
      const code = (error as { code?: string }).code;
      if (releasesUncertain(code)) pending.clear();
      else pending.failed(code, previouslyUncertain);
      store();
      render();
      if (code === "access_denied") denied();
      throw error;
    }
    if (owner !== profile() || pending.command !== command) return;
    pending.clear();
    store();
    shown = review;
    get<HTMLInputElement>("admin-review-note").value = "";
    reviews = (await read<{ reviews: AccessReviewSummary[] }>("admin/reviews"))
      .reviews;
    render();
  }
  get<HTMLFormElement>("admin-review-form").onsubmit = (e) => {
    e.preventDefault();
    if (busy()) return;
    void run(async () => {
      if (pending.command)
        throw Error("Retry or discard the outstanding confirmation first.");
      const current = members();
      if (!current)
        throw Error(
          "Reload accounts to read current access before confirming it.",
        );
      pending.begin("admin/reviews/record", {
        note: get<HTMLInputElement>("admin-review-note").value.trim(),
        members: current,
      });
      store();
      render();
      await send();
    });
  };
  get("admin-review-retry").onclick = () => {
    if (!busy()) void run(send);
  };
  get("admin-review-discard").onclick = () => {
    if (busy()) return;
    pending.clear();
    store();
    render();
  };
  get("admin-review-export").onclick = () => {
    if (!busy() && shown)
      downloadCsv(
        `leanetrm-access-review-${shown.at.slice(0, 10)}.csv`,
        reviewCsv(shown),
      );
  };
  return {
    load,
    clear() {
      reviews = undefined;
      shown = undefined;
      render();
    },
    reset() {
      pending.clear();
      reviews = undefined;
      shown = undefined;
      render();
    },
    unconfirmed: () => !!pending.command,
  };
}
