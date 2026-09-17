/**
 * Content script entry for Reddit. Runs at document_start on every Reddit host,
 * in every frame, so embedded Reddit is covered as well as reddit.com itself.
 *
 * Requests go to Reddit from the page's own origin with the browser's own
 * session, which is what Reddit's pages themselves do, so the checks are not
 * mistaken for scripted traffic the way requests from elsewhere are.
 */
import { start } from "./reddit-filter";

start(window, async (path) => {
  const response = await fetch(path, { credentials: "include", headers: { accept: "application/json" } });
  return { status: response.status, contentType: response.headers.get("content-type"), text: await response.text() };
});
