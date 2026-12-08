import { useEffect, useRef, type ReactNode } from "react";
import { Navbar } from "@heroui-pro/react";
import { Toolbar } from "@heroui/react";
import { Minus, Square, Copy, Xmark } from "@gravity-ui/icons";
import { IconButton } from "./IconButton";
import { send, useHost, useSurfaceReady } from "./bridge";

export function WindowDock({
  title,
  children,
  closeLabel = "关闭窗口",
}: {
  title: string;
  children?: ReactNode;
  closeLabel?: string;
}) {
  const state = useHost();
  const frame = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const root = frame.current;
    if (!root || !state.dockEnabled) return;
    let pending = 0, previous = "";
    const publish = () => {
      pending = 0;
      const bounds = root.getBoundingClientRect();
      const controls = [...root.querySelectorAll<HTMLElement>("button, a, input, textarea, select, [role=tab], [role=button], [role=menuitem], [contenteditable=true], [data-no-window-drag]")]
        .filter(element => element.getClientRects().length && getComputedStyle(element).visibility !== "hidden")
        .map(element => {
          const rect = element.getBoundingClientRect();
          // Scrolled tabs must not cover the empty space outside their viewport.
          const clip = element.closest(".tabs__list-container__scroller")?.getBoundingClientRect() ?? bounds;
          return { left: Math.max(bounds.left, clip.left, rect.left), top: Math.max(bounds.top, clip.top, rect.top),
            right: Math.min(bounds.right, clip.right, rect.right), bottom: Math.min(bounds.bottom, clip.bottom, rect.bottom) };
        }).filter(r => r.right > r.left && r.bottom > r.top);
      const edges = [...new Set([bounds.top, bounds.bottom, ...controls.flatMap(r => [r.top, r.bottom])])].sort((a, b) => a - b);
      const rects: { x: number; y: number; width: number; height: number }[] = [];
      for (let i = 1; i < edges.length; i++) {
        const top = edges[i - 1], bottom = edges[i];
        let left = bounds.left;
        for (const block of controls.filter(r => r.top < bottom && r.bottom > top).sort((a, b) => a.left - b.left)) {
          if (block.left > left) rects.push({ x: left, y: top, width: block.left - left, height: bottom - top });
          left = Math.max(left, block.right);
        }
        if (left < bounds.right) rects.push({ x: left, y: top, width: bounds.right - left, height: bottom - top });
      }
      const json = JSON.stringify(rects);
      if (json !== previous) { previous = json; send("window.caption", { rects }); }
    };
    const schedule = () => { if (!pending) pending = requestAnimationFrame(publish); };
    const resize = new ResizeObserver(schedule);
    resize.observe(root);
    root.querySelectorAll("button,[role=tab]").forEach(element => resize.observe(element));
    const changes = new MutationObserver(records => {
      if (records.some(record => record.type === "childList")) {
        resize.disconnect(); resize.observe(root);
        root.querySelectorAll("button,[role=tab]").forEach(element => resize.observe(element));
      }
      schedule();
    });
    changes.observe(root, { subtree: true, childList: true, attributes: true, characterData: true });
    root.addEventListener("scroll", schedule, true);
    window.addEventListener("resize", schedule);
    schedule();
    return () => {
      resize.disconnect(); changes.disconnect(); cancelAnimationFrame(pending);
      root.removeEventListener("scroll", schedule, true); window.removeEventListener("resize", schedule);
      send("window.caption", { rects: [] });
    };
  }, [state.dockEnabled]);
  useSurfaceReady();
  useEffect(() => {
    const menu = (event: KeyboardEvent) => {
      if (event.altKey && event.code === "Space") {
        event.preventDefault();
        send("window.system-menu");
      }
    };
    window.addEventListener("keydown", menu);
    return () => window.removeEventListener("keydown", menu);
  }, []);
  return (
    <div ref={frame} className="dock-frame" data-active={state.windowActive !== false}>
      <Navbar
        position="floating"
        height="48px"
        maxWidth="full"
        aria-label={title}
        className="window-dock"
        shouldBlockScroll={false}
      >
        <Navbar.Header>
          <Navbar.Brand className="dock-brand">
            <img className="dock-mark" src="/brand.png" alt="" draggable={false} />
            <span className="dock-title">{title}</span>
          </Navbar.Brand>
          {children}
          <div className="dock-drag" aria-label="拖动窗口；双击最大化或还原"><span aria-hidden="true" /></div>
          {state.dockEnabled && (
            <Toolbar className="caption-controls" aria-label="窗口控制">
              <IconButton
                variant="ghost"
                size="sm"
                aria-label="最小化窗口"
                onPress={() => send("window.minimize")}
              >
                <Minus />
              </IconButton>
              <IconButton
                variant="ghost"
                size="sm"
                aria-label={state.windowMaximized ? "还原窗口" : "最大化窗口"}
                onPress={() => send("window.maximize")}
              >
                {state.windowMaximized ? <Copy /> : <Square />}
              </IconButton>
              <IconButton
                variant="ghost"
                size="sm"
                className="caption-close"
                aria-label={closeLabel}
                onPress={() => send("window.close")}
              >
                <Xmark />
              </IconButton>
            </Toolbar>
          )}
        </Navbar.Header>
      </Navbar>
    </div>
  );
}
