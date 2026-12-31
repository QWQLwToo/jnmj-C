import { useEffect, useLayoutEffect, useRef } from "react";
import { Button, Chip, Tabs, Toolbar } from "@heroui/react";
import {
  ArrowLeft,
  ArrowRight,
  ArrowRotateRight,
  ChevronDown,
  Ellipsis,
  Gear,
  ListUl,
  Plus,
  Volume,
  VolumeSlash,
  Xmark,
} from "@gravity-ui/icons";
import { send, useHost, openOverlay, motionEnabled } from "./bridge";
import { IconButton } from "./IconButton";
import { WindowDock } from "./WindowDock";
import MainPanel from "./MainPanel";

export default function TabStrip() {
  const state = useHost(),
    active = state.tabs.find((t) => t.active),
    id = active?.id || "";
  const dragging = useRef<{ id: string; dropped: boolean } | null>(null);
  const strip = useRef<HTMLDivElement>(null);
  const previousChannels = useRef(new Map<string, string>());
  useLayoutEffect(() => {
    for (const tab of state.tabs) {
      const previous = previousChannels.current.get(tab.id);
      if (previous && previous !== tab.channel && motionEnabled(state.animations))
        strip.current?.querySelector(`[data-channel-for="${CSS.escape(tab.id)}"] .chip`)?.animate([{ opacity: 0.5 }, { opacity: 1 }], 180);
    }
    previousChannels.current = new Map(state.tabs.map(tab => [tab.id, tab.channel]));
  }, [state.tabs, state.animations]);
  useLayoutEffect(() => {
    const root = strip.current;
    if (!root) return;
    // Keep the selected tab visible after a resize without scrolling the Dock.
    const reveal = () => {
      const scroller = root.querySelector<HTMLElement>(".tabs__list-container__scroller");
      const selected = root.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]');
      if (!scroller || !selected) return;
      const view = scroller.getBoundingClientRect(), tab = selected.getBoundingClientRect();
      if (tab.left < view.left) scroller.scrollLeft -= view.left - tab.left;
      else if (tab.right > view.right) scroller.scrollLeft += tab.right - view.right;
    };
    let frame = 0;
    const schedule = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(reveal);
    };
    const observer = new ResizeObserver(schedule);
    observer.observe(root);
    const scroller = root.querySelector<HTMLElement>(".tabs__list-container__scroller");
    if (scroller) observer.observe(scroller);
    schedule();
    return () => { observer.disconnect(); cancelAnimationFrame(frame); };
  }, [id, state.tabs.length, state.tabActionLayout]);
  useEffect(() => {
    const media = matchMedia("(prefers-color-scheme: dark)");
    const apply = () => {
      document.documentElement.classList.toggle(
        "dark",
        state.theme === "Dark" || (state.theme === "System" && media.matches),
      );
      document.documentElement.dataset.motion = state.animations ? "on" : "off";
    };
    apply();
    media.addEventListener("change", apply);
    return () => media.removeEventListener("change", apply);
  }, [state.theme, state.animations]);
  useEffect(() => {
    const key = (event: KeyboardEvent) => {
      const key = event.key.length === 1 ? event.key.toLowerCase() : event.key;
      if (event.ctrlKey && !event.altKey && ["t", "w", "r", "Tab"].includes(key)) {
        event.preventDefault();
        if (!event.repeat || key === "Tab") send("tabs.shortcut", { key, shift: event.shiftKey });
      } else if (event.altKey && !event.ctrlKey && ["ArrowLeft", "ArrowRight"].includes(key)) {
        event.preventDefault();
        if (key === "ArrowLeft" ? state.canGoBack : state.canGoForward) send(key === "ArrowLeft" ? "dock.back" : "dock.forward");
      }
      if (event.key === "Escape") dragging.current = null;
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [state.canGoBack, state.canGoForward]);
  return (
    <><WindowDock title="锦囊妙计">
      <Toolbar className="dock-nav" aria-label="页面导航">
        <IconButton
          size="sm"
          variant="ghost"
          className="dock-secondary"
          aria-label="后退 (Alt+←)"
          isDisabled={!state.canGoBack}
          onPress={() => send("dock.back")}
        >
          <ArrowLeft />
        </IconButton>
        <IconButton
          size="sm"
          variant="ghost"
          className="dock-secondary"
          aria-label="前进 (Alt+→)"
          isDisabled={!state.canGoForward}
          onPress={() => send("dock.forward")}
        >
          <ArrowRight />
        </IconButton>
        <IconButton
          size="sm"
          variant="ghost"
          aria-label="刷新 (Ctrl+R)"
          onPress={() => send("dock.refresh")}
        >
          <ArrowRotateRight />
        </IconButton>
        <IconButton
          size="sm"
          variant="ghost"
          className="dock-secondary"
          aria-label="所有标签页与最近关闭"
          data-menu-trigger aria-haspopup="menu" aria-expanded={state.openOverlayToken === "tabs-list:dock"}
          onPress={(event) => openOverlay("tabs-list", event.target)}
        >
          <ListUl />
        </IconButton>
      </Toolbar>
      <div className="tabstrip" ref={strip} onKeyDown={event => {
        if (event.key !== "ContextMenu" && !(event.shiftKey && event.key === "F10")) return;
        const tab = (event.target as HTMLElement).closest<HTMLElement>("[role=tab][data-tab-id]");
        if (tab) { event.preventDefault(); openOverlay("tab", tab, { id: tab.dataset.tabId }); }
      }}>
        <Tabs
          className="game-tabs"
          selectedKey={id}
          onSelectionChange={(key) => send("tabs.select", { id: String(key) })}
        >
          <Tabs.ListContainer>
            <Tabs.List aria-label="游戏标签">
              {state.tabs.map((tab) => (
                <Tabs.Tab id={tab.id} key={tab.id}
                  aria-label={`标签 ${tab.slot}，${tab.channel}，${tab.nick || "未登录"}${tab.muted ? "，已静音" : ""}`}
                  data-menu-trigger data-tab-id={tab.id}>
                  <span
                    className="tab-content"
                    draggable
                    onDragStart={(event) => {
                      dragging.current = { id: tab.id, dropped: false };
                      event.dataTransfer.effectAllowed = "move";
                      event.dataTransfer.setData(
                        "application/x-jinnang-tab",
                        tab.id,
                      );
                    }}
                    onDragOver={(event) => {
                      if (dragging.current) {
                        event.preventDefault();
                        event.dataTransfer.dropEffect = "move";
                      }
                    }}
                    onDrop={(event) => {
                      const source = dragging.current;
                      if (!source) return;
                      event.preventDefault();
                      source.dropped = true;
                      send("tabs.reorder", { id: source.id, before: tab.id });
                    }}
                    onDragEnd={(event) => {
                      const source = dragging.current;
                      dragging.current = null;
                      if (
                        source &&
                        !source.dropped &&
                        event.dataTransfer.dropEffect === "none" &&
                        (event.screenX || event.screenY) &&
                        (event.clientY > 80 ||
                          event.clientY < 0 ||
                          event.clientX < 0 ||
                          event.clientX > innerWidth)
                      )
                        send("tabs.detach", { id: source.id });
                    }}
                    onContextMenu={(event) => {
                      event.preventDefault();
                      openOverlay("tab", event.currentTarget, { id: tab.id });
                    }}
                    onAuxClick={(event) => {
                      if (event.button === 1) {
                        event.preventDefault();
                        send("tabs.close", { id: tab.id });
                      }
                    }}
                  >
                    <span className="tab-slot">{tab.slot}</span>
                    <Button size="sm" variant="ghost" className="tab-channel" aria-label={`切换标签 ${tab.slot} 的渠道：${tab.channel}`}
                      data-menu-trigger data-channel-for={tab.id} aria-haspopup="menu" aria-expanded={state.openOverlayToken === `channel:${tab.id}`}
                      onClick={(event) => event.stopPropagation()}
                      onHoverStart={() => send("overlay.prepare")} onFocus={(event) => { if (event.currentTarget.matches(":focus-visible")) send("overlay.prepare"); }}
                      onPress={(event) => openOverlay("channel", event.target, { id: tab.id })}>
                      <Chip size="sm" variant="soft">{tab.channel}</Chip><ChevronDown />
                    </Button>
                    <span className="tab-nick">{tab.nick || "未登录"}</span>
                    {tab.muted && <VolumeSlash className="tab-muted" />}
                    {state.tabActionLayout === "Inline" && <IconButton size="sm" variant="ghost" className="tab-inline-close"
                      onClick={(event) => event.stopPropagation()}
                      aria-label={`关闭标签 ${tab.slot}`} onPress={() => send("tabs.close", { id: tab.id })}><Xmark /></IconButton>}
                  </span>
                  <Tabs.Indicator />
                </Tabs.Tab>
              ))}
            </Tabs.List>
          </Tabs.ListContainer>
          {state.tabs.map((tab) => (
            <Tabs.Panel id={tab.id} key={tab.id} className="sr-only">
              {tab.nick || "未登录"}
            </Tabs.Panel>
          ))}
        </Tabs>
        <div className="tabstrip-actions">
          {state.slotSnapshot && <span className="slot-count" aria-label={`全局${state.slotSnapshot.activeSlotCount}个卡槽`}>
            {state.slotSnapshot.activeSlotCount}个卡槽
          </span>}
          <IconButton
            size="sm"
            variant="ghost"
            className="tab-add"
            aria-label="新建标签 (Ctrl+T)"
            onPress={() => send("tabs.add")}
          >
            <Plus />
          </IconButton>
          {active && (
            <Toolbar className="active-tab-actions" aria-label={`当前标签 ${active.slot} 的操作`}>
              <span className="active-tab-label">当前标签</span>
              <IconButton size="sm" variant="secondary" className="active-tab-secondary" aria-label={active.muted ? "取消标签静音" : "静音此标签"}
                aria-pressed={active.muted}
                onPress={() => send("tabs.mute", { id })}>{active.muted ? <VolumeSlash /> : <Volume />}</IconButton>
              <IconButton size="sm" variant="secondary" aria-label="当前标签操作"
                data-menu-trigger aria-haspopup="menu" aria-expanded={state.openOverlayToken === `tab:${id}`}
                onPress={(event) => openOverlay("tab", event.target, { id })}><ChevronDown /></IconButton>
              <IconButton size="sm" variant="danger-soft" className="active-tab-secondary" aria-label="关闭当前标签 (Ctrl+W)"
                onPress={() => send("tabs.close", { id })}><Xmark /></IconButton>
            </Toolbar>
          )}
        </div>
      </div>
      <Toolbar className="dock-actions" aria-label="客户端操作">
        <IconButton
          size="sm"
          variant="ghost"
          className="dock-secondary"
          aria-label={state.partiallyMuted ? "切换各标签静音" : state.allMuted ? "取消全体静音" : "全体静音"}
          aria-pressed={state.partiallyMuted ? "mixed" : Boolean(state.allMuted)}
          onPress={() => send("dock.mute")}
        >
          {state.allMuted ? <VolumeSlash /> : <Volume className={state.partiallyMuted ? "opacity-60" : undefined} />}
        </IconButton>
        <IconButton
          size="sm"
          variant="ghost"
          className="dock-settings"
          aria-label="客户端设置"
          onHoverStart={() => send("dock.prepare-settings")}
          onFocus={(event) => { if (event.currentTarget.matches(":focus-visible")) send("dock.prepare-settings"); }}
          onPress={() => send("dock.settings")}
        >
          <Gear />
        </IconButton>
        <IconButton
          size="sm"
          variant="ghost"
          aria-label="更多功能"
          data-menu-trigger aria-haspopup="menu" aria-expanded={state.openOverlayToken === "more:dock"}
          onPress={(event) => openOverlay("more", event.target)}
        >
          <Ellipsis />
        </IconButton>
      </Toolbar>
    </WindowDock>
    <MainPanel />
    </>
  );
}
