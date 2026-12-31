import { useEffect, useSyncExternalStore } from "react";
import { readStartupSnapshot, type StartupSnapshot } from "./startup";
export type Node = {
  id: string;
  kind: string;
  text?: string;
  heading?: string;
  value?: string | number | boolean;
  disabled?: boolean;
  min?: number;
  max?: number;
  step?: number;
  options?: string[];
  children?: Node[];
};
export type Account = {
  id: string;
  nick: string;
  channel: string;
  lastUsedAt: number;
  kind: string;
};
export type Plugin = {
  id: string;
  name: string;
  version: string;
  enabled: boolean;
  source: string;
  status: string;
  note?: string;
};
export type State = {
  type: string;
  section: string;
  version: string;
  versions?: { name: string; version: string; detail: string }[];
  theme: string;
  animations: boolean;
  dockEnabled?: boolean;
  windowMaximized?: boolean;
  windowActive?: boolean;
  canGoBack?: boolean;
  canGoForward?: boolean;
  allMuted?: boolean;
  partiallyMuted?: boolean;
  openOverlayToken?: string | null;
  tabActionLayout?: string;
  savedAt?: string | null;
  persistencePhase?: string;
  busyAction?: string | null;
  splash?: { stage: string; completed: number; total: number; phase: string; modules?: string[]; retrying?: boolean; error?: string };
  startup?: StartupSnapshot;
  componentUpdates?: { component: string; bundledVersion: string; availableVersion: string; latestVersion?: string | null; phase: string; error?: string | null; runningVersions?: string[] }[];
  slotSnapshot?: { sequence: number; activeSlotCount: number; windowSlotCount: number; loadingCount: number; failedCount: number };
  authSession?: { schemaVersion: number; generation: number; providerId: string; phase: "idle" | "working" | "ready" | "failed";
    stage: string; progress: null; canCancel: boolean; canRetry: boolean; errorCode: string | null; message: string } | null;
  updatePresentation?: number;
  updateCloseRequested?: boolean;
  update?: { revision: number; phase: string; channel: number; progress: number; message: string;
    version?: string; notes?: string; installer?: boolean; hasOffer: boolean; failedAction?: string | null;
    bytes?: number; totalBytes?: number | null; bytesPerSecond?: number; indeterminate?: boolean };
  viewport?: { mode: number; percent: number; handles: boolean };
  overlay?: { id: string; kind: string; label: string; searchable?: boolean; error?: boolean; closing?: boolean; direction?: "forward" | "back"; maxWidth?: number; maxHeight?: number; items?: { id: string; text: string; selected: boolean; danger: boolean; group?: string; disabled?: boolean; submenu?: boolean; icon?: string; siteIcon?: string }[] };
  nodes: Node[];
  accounts: Account[];
  plugins: Plugin[];
  market?: {
    revision: number; version: string; syncedAt?: string | null; online: boolean; error?: string | null;
    plugins: { id: string; name: string; version: string; description: string; installed: boolean;
      enabled: boolean; available: boolean; status: string }[];
  } | null;
  marketAvailable: boolean;
  marketEnabled: boolean;
  status: string;
  terminal: string;
  terminalRevision?: number;
  warningCount?: number;
  terminalView?: { query: string; source?: string; level?: string; slot?: string; paused: boolean; errors: boolean; follow: boolean; diagnostics?: boolean };
  pages: { id: string; title: string }[];
  tabs: {
    id: string;
    nick: string;
    channel: string;
    muted: boolean;
    active: boolean;
    slot: number;
  }[];
  dialog?: {
    id: string;
    title: string;
    nodes: Node[];
    primary: string;
    secondary: string;
    close: string;
  };
  toast?: { text: string; error: boolean };
  main?: {
    id: string; kind: string; title: string; text: string; status: string;
    image: string; retry: boolean; safeRetry: boolean; diagnostics: boolean;
    loading: boolean; confirmed: boolean; width: number; height: number;
  } | null;
};
declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (data: unknown) => void;
        addEventListener: (
          event: string,
          callback: (event: MessageEvent) => void,
        ) => void;
        removeEventListener: (
          event: string,
          callback: (event: MessageEvent) => void,
        ) => void;
      };
    };
  }
}
let state: State = {
  type: "bootstrap",
  section: "General",
  version: "",
  theme: "System",
  animations: true,
  nodes: [],
  accounts: [],
  plugins: [],
  marketAvailable: false,
  marketEnabled: false,
  status: "正在连接客户端…",
  terminal: "closed",
  pages: [],
  tabs: [],
};
const listeners = new Set<() => void>();
type Notice = { text: string; error: boolean };
let pendingNotices: Notice[] = [];
export type Line = {
  id: number;
  time: string;
  level: string;
  category: string;
  text: string;
  source?: "Client" | "Daxiaochao" | "Jinnangdai" | "CustomPlugin" | "ChannelProtocol" | null;
  action?: string | null;
  result?: "Accepted" | "Success" | "Cancelled" | "Failure" | null;
  slot?: number | null;
};
let output: Line[] = [];
const outputListeners = new Set<() => void>();
type OperationCounts = { total: number; client: number; daxiaochao: number; jinnangdai: number; customPlugin?: number };
let counts: OperationCounts = { total: 0, client: 0, daxiaochao: 0, jinnangdai: 0 };
const countListeners = new Set<() => void>();
window.chrome?.webview?.addEventListener("message", (e) => {
  if (e.data?.type === "startup") {
    const startup = readStartupSnapshot(e.data, state.startup?.generation);
    if (!startup) return;
    state = { ...state, type: "state", startup,
      theme: typeof e.data.theme === "string" ? e.data.theme : state.theme,
      animations: typeof e.data.animations === "boolean" ? e.data.animations : state.animations };
    listeners.forEach((l) => l());
  } else if (e.data?.type === "state") {
    const { startup: rawStartup, ...fields } = e.data as Record<string, unknown>;
    const startup = rawStartup === undefined ? undefined : readStartupSnapshot(rawStartup, state.startup?.generation);
    // Keep the ordinary state contract intact, while validating the optional
    // startup snapshot with the same generation gate as type:"startup".
    state = { ...state, ...fields, type: "state", ...(startup ? { startup } : {}) } as State;
    listeners.forEach((l) => l());
  } else if (e.data?.type === "toast") {
    pendingNotices = [...pendingNotices, { text: String(e.data.text || ""), error: Boolean(e.data.error) }].slice(-3);
    state = { ...state, toast: e.data };
    listeners.forEach((l) => l());
  } else if (e.data?.type === "overlay-focus-return") {
    document.querySelector<HTMLElement>("[data-return-focus]")?.focus({ preventScroll: true });
  } else if (e.data?.type === "operation-counts" && e.data.counts && e.data.counts.total !== counts.total) {
    counts = e.data.counts;
    countListeners.forEach(listener => listener());
  } else if (e.data?.type === "output" && Array.isArray(e.data.lines)) {
    output = (e.data.reset ? e.data.lines : [...output, ...e.data.lines]).slice(-400);
    outputListeners.forEach((l) => l());
  }
});
function subscribeCounts(listener: () => void) {
  countListeners.add(listener);
  return () => { countListeners.delete(listener); };
}
export function useOperationCounts() {
  return useSyncExternalStore(subscribeCounts, () => counts);
}
export function useOutput() {
  return useSyncExternalStore(
    (l) => {
      outputListeners.add(l);
      return () => outputListeners.delete(l);
    },
    () => output,
  );
}
export function clearOutput() {
  output = [];
  outputListeners.forEach((l) => l());
}
export function send(action: string, data: Record<string, unknown> = {}) {
  const operationId = crypto.randomUUID();
  window.chrome?.webview?.postMessage({ action, ...(document.documentElement.dataset.surface === "overlay" ? { overlayId: state.overlay?.id } : {}), ...data, schemaVersion: 1, operationId });
  return operationId;
}
export function useHost() {
  return useSyncExternalStore(
    (l) => {
      listeners.add(l);
      return () => listeners.delete(l);
    },
    () => state,
  );
}
export function clearToast() {
  state = { ...state, toast: undefined };
  listeners.forEach((l) => l());
}
export function takeNotices() {
  const notices = pendingNotices;
  pendingNotices = [];
  clearToast();
  return notices;
}
export function useSurfaceReady(reportPainted = true) {
  const host = useHost();
  const reduceMotion = useReducedMotion(host.animations);
  useEffect(() => { send("ready"); }, []);
  useEffect(() => {
    if (host.type !== "state") return;
    const media = matchMedia("(prefers-color-scheme: dark)");
    const apply = () => { document.documentElement.classList.toggle("dark", host.theme === "Dark" || (host.theme === "System" && media.matches));
      document.documentElement.dataset.motion = host.animations ? "on" : "off";
      document.documentElement.dataset.reduceMotion = String(reduceMotion);
      if (!motionEnabled(host.animations)) document.getAnimations().forEach(animation => animation.cancel()); };
    apply(); media.addEventListener("change", apply);
    return () => media.removeEventListener("change", apply);
  }, [host.type, host.theme, host.animations, reduceMotion]);
  useEffect(() => {
    if (!reportPainted || host.type !== "state") return;
    let second = 0;
    const first = requestAnimationFrame(() => { second = requestAnimationFrame(() => send("painted")); });
    return () => { cancelAnimationFrame(first); cancelAnimationFrame(second); };
  }, [host.type, host.overlay?.id, reportPainted]);
}

const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
function subscribeMotion(listener: () => void) {
  reducedMotion.addEventListener("change", listener);
  return () => reducedMotion.removeEventListener("change", listener);
}
export function useReducedMotion(animations: boolean) {
  const reduced = useSyncExternalStore(subscribeMotion, () => reducedMotion.matches);
  useEffect(() => {
    if (!animations || reduced) document.getAnimations().forEach(animation => animation.cancel());
  }, [animations, reduced]);
  return !animations || reduced;
}
export function openOverlay(kind: string, element: Element, data: Record<string, unknown> = {}) {
  // React Aria's PressEvent.target may be the Chip text or chevron inside a
  // menu button. Always measure and restore focus to the owning trigger.
  const trigger = element.closest<HTMLElement>("[data-menu-trigger]") ??
    (element instanceof HTMLElement ? element : null);
  if (trigger?.matches("[data-menu-trigger]")) {
    document.querySelector("[data-return-focus]")?.removeAttribute("data-return-focus");
    trigger.setAttribute("data-return-focus", "");
  }
  const bounds = (trigger ?? element).getBoundingClientRect();
  send("overlay.open", { kind, x: bounds.left, y: bounds.bottom + 3, token: `${kind}:${data.id ?? data.token ?? "dock"}`, ...data });
}

export function motionEnabled(animations: boolean) {
  return animations && !matchMedia("(prefers-reduced-motion: reduce)").matches;
}
