// How the browser extension gets into each browser. Once it is published in a
// browser's store, the service installs it there itself through policy; until then
// it is loaded from the folder the installer leaves beside the app.
import type { components } from "./api-types";

type ExtensionSeen = components["schemas"]["ExtensionSeen"];

export function ExtensionSetupSteps({ seen }: { seen: ExtensionSeen | undefined }) {
  const edgeAuto = !!seen?.edgeInstalledAutomatically, chromeAuto = !!seen?.chromeInstalledAutomatically;
  const manual = [!edgeAuto && "Edge", !chromeAuto && "Chrome"].filter(Boolean) as string[];
  const pages = manual.map(b => <code key={b}>{b === "Edge" ? "edge://extensions" : "chrome://extensions"}</code>);

  return (
    <>
      {(edgeAuto || chromeAuto) && (
        <p className="note">
          {edgeAuto && chromeAuto ? "Edge and Chrome get" : edgeAuto ? "Edge gets" : "Chrome gets"} the extension
          automatically once blocking is on; restart the browser if it doesn't appear within a minute. The browser
          then says it is "managed by your organization": that's Follow-Through, and it goes when you uninstall.
        </p>
      )}
      {manual.length > 0 && (
        <ol className="steps-list">
          <li>In {manual.join(" or ")} open {pages.length === 2 ? <>{pages[0]} or {pages[1]}</> : pages[0]}.</li>
          <li>Turn on <b>Developer mode</b>, choose <b>Load unpacked</b>.</li>
          <li>Pick <code>C:\Program Files\Follow-Through\extension</code>. This page notices within a minute.</li>
        </ol>
      )}
    </>
  );
}
