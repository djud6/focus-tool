import { Window as HappyWindow } from "happy-dom";
import { afterEach, describe, expect, it } from "vitest";
import { MARKER_WATCH_MS, start, type FilterHandle } from "../src/reddit-filter";

type Reply = { status: number; contentType: string | null; text: string };

const json = (status: number, body: unknown): Reply => ({
  status,
  contentType: "application/json; charset=UTF-8",
  text: JSON.stringify(body)
});
const refused: Reply = { status: 403, contentType: "text/html", text: "<html>blocked</html>" };

const sub = (over18: boolean) => json(200, { kind: "t5", data: { over18 } });
const posts = (...items: [string, boolean][]) =>
  json(200, { kind: "Listing", data: { children: items.map(([name, over_18]) => ({ kind: "t3", data: { name, over_18 } })) } });

let win: HappyWindow;
let handle: FilterHandle;
let calls: string[];

function setup(url: string, html: string, route: (path: string) => Reply) {
  win = new HappyWindow({ url });
  win.document.body.innerHTML = html;
  calls = [];
  handle = start(win as unknown as Window & typeof globalThis, async (path) => {
    calls.push(path);
    return route(path);
  });
  return win.document;
}

const pageState = () => win.document.documentElement.getAttribute("data-focus-tool-page");
const blocked = () => win.document.getElementById("focus-tool-reddit-block") !== null;
const state = (id: string) => win.document.getElementById(id)?.getAttribute("data-focus-tool");

afterEach(async () => {
  handle?.stop();
  await win?.happyDOM.close();
});

describe("pages", () => {
  it("shows a safe subreddit once it is cleared", async () => {
    setup("https://www.reddit.com/r/cats/", "", () => sub(false));
    expect(pageState()).toBe("pending"); // Hidden until cleared, so nothing flashes.

    await handle.settled();

    expect(pageState()).toBeNull();
    expect(blocked()).toBe(false);
  });

  it("blocks an adult subreddit", async () => {
    setup("https://www.reddit.com/r/adult_example/", "", () => sub(true));
    await handle.settled();

    expect(pageState()).toBe("blocked");
    expect(blocked()).toBe(true);
  });

  it("blocks a private or quarantined community Reddit will not vouch for", async () => {
    setup("https://www.reddit.com/r/hidden/", "", () => json(403, { reason: "quarantined" }));
    await handle.settled();

    expect(blocked()).toBe(true);
  });

  it("blocks a post whose own flag is adult, even in a safe subreddit", async () => {
    setup("https://www.reddit.com/r/pics/comments/abc123/title/", "", (path) =>
      path.includes("/about.json") ? sub(false) : posts(["t3_abc123", true])
    );
    await handle.settled();

    expect(blocked()).toBe(true);
  });

  it("blocks the random adult subreddit without asking Reddit", async () => {
    setup("https://www.reddit.com/r/randnsfw", "", () => sub(false));
    await handle.settled();

    expect(blocked()).toBe(true);
    expect(calls).toEqual([]);
  });

  it(
    "when Reddit refuses the check, falls back to the page and does not block Reddit wholesale",
    async () => {
      setup("https://www.reddit.com/r/cats/", "<shreddit-subreddit-header></shreddit-subreddit-header>", () => refused);
      await handle.settled();

      expect(blocked()).toBe(false);
      expect(pageState()).toBeNull();
    },
    MARKER_WATCH_MS + 3000
  );

  it(
    "when Reddit refuses the check, still blocks a page carrying an adult marker",
    async () => {
      setup("https://www.reddit.com/r/some_community/", "<shreddit-subreddit-header nsfw></shreddit-subreddit-header>", () => refused);
      await handle.settled();

      expect(blocked()).toBe(true);
    },
    MARKER_WATCH_MS + 3000
  );

  it("judges each in-app navigation afresh, and lifts the block on leaving", async () => {
    setup("https://www.reddit.com/r/cats/", "", (path) => (path.includes("adult_example") ? sub(true) : sub(false)));
    await handle.settled();
    expect(blocked()).toBe(false);

    win.history.pushState({}, "", "/r/adult_example/");
    await new Promise((r) => setTimeout(r, 400)); // The address is watched every 250ms.
    await handle.settled();
    expect(blocked()).toBe(true);

    win.history.pushState({}, "", "/r/popular/");
    await new Promise((r) => setTimeout(r, 400));
    await handle.settled();
    expect(blocked()).toBe(false);
    expect(pageState()).toBeNull();
  });
});

describe("feeds", () => {
  const feed = `
    <shreddit-post id="t3_aaa"></shreddit-post>
    <shreddit-post id="t3_bbb"></shreddit-post>
    <shreddit-post id="t3_ccc"></shreddit-post>`;

  it("shows safe posts and keeps adult and unvouched posts hidden, in one request", async () => {
    setup("https://www.reddit.com/r/popular/", feed, () => posts(["t3_aaa", false], ["t3_bbb", true]));
    await handle.settled();

    expect(state("t3_aaa")).toBe("safe");
    expect(state("t3_bbb")).toBe("adult");
    expect(state("t3_ccc")).toBe("adult"); // Missing from Reddit's answer.
    expect(calls).toHaveLength(1);
    expect(calls[0]).toContain("t3_aaa,t3_bbb,t3_ccc");
  });

  it("hides a post carrying a marker without asking Reddit", async () => {
    setup("https://www.reddit.com/r/popular/", '<shreddit-post id="t3_ddd" nsfw></shreddit-post>', () => posts());
    await handle.settled();

    expect(state("t3_ddd")).toBe("adult");
    expect(calls).toEqual([]);
  });

  it("when Reddit refuses, shows unmarked posts rather than emptying every feed", async () => {
    setup("https://www.reddit.com/r/popular/", feed, () => refused);
    await handle.settled();

    expect(state("t3_aaa")).toBe("safe");
  });

  it("judges posts that load later, as infinite scroll adds them", async () => {
    const doc = setup("https://www.reddit.com/r/popular/", "", () => posts(["t3_eee", true]));
    await handle.settled();

    const later = doc.createElement("shreddit-post");
    later.id = "t3_eee";
    doc.body.appendChild(later);
    await new Promise((r) => setTimeout(r, 50));
    await handle.settled();

    expect(state("t3_eee")).toBe("adult");
  });

  it("re-hides a shown post if Reddit marks it adult afterwards", async () => {
    const doc = setup("https://www.reddit.com/r/popular/", '<shreddit-post id="t3_fff"></shreddit-post>', () =>
      posts(["t3_fff", false])
    );
    await handle.settled();
    expect(state("t3_fff")).toBe("safe");

    doc.getElementById("t3_fff")!.setAttribute("nsfw", "");
    await new Promise((r) => setTimeout(r, 50));

    expect(state("t3_fff")).toBe("adult");
  });
});
