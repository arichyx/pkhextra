import React from "react";
import ReactDOM from "react-dom/client";
import App from "./App";
import "./index.css";

if (import.meta.env.DEV) {
  // Debug: let test scripts call store actions directly
  void Promise.all([import("@/lib/store"), import("@/lib/api"), import("@tauri-apps/api/core")]).then(([store, api, core]) => {
    Object.assign(window, { __pk: { ...store, ...api, log: (msg: unknown) => core.invoke("debug_log", { msg: typeof msg === "string" ? msg : JSON.stringify(msg) }) } });
  });
}

ReactDOM.createRoot(document.getElementById("root") as HTMLElement).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>,
);
