import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties } from "react";
import { Button, Dropdown, Header, Label, SearchField, Tooltip } from "@heroui/react";
import { Check, ChevronRight, Gear, Person, Code, ArrowDownToLine, CircleQuestion, Layers, ArrowLeft, ArrowRight, ArrowUpRightFromSquare, ArrowRotateRight, SquarePlus, VolumeSlash, Globe, QrCode, Xmark, ClockArrowRotateLeft } from "@gravity-ui/icons";
import { motionEnabled, send, useHost, useSurfaceReady } from "./bridge";
import { Notifications } from "./Notifications";

// Preserve native command icon metadata; structured tab/channel commands use
// their stable IDs. Unknown/generated entries keep a consistent fallback icon.
const commandIcons = { "\uE77B": Person, "\uE713": Gear, "\uE82D": Code, "\uE896": ArrowDownToLine, "\uE946": CircleQuestion, "\uE711": Xmark };
function MenuIcon({ item }: { item: NonNullable<NonNullable<ReturnType<typeof useHost>["overlay"]>["items"]>[number] }) {
  const [failedKey, setFailedKey] = useState<string | null>(null);
  const Icon = commandIcons[item.icon as keyof typeof commandIcons]
    ?? ({ "back": ArrowLeft, "tabs.previous": ArrowLeft, "tabs.next": ArrowRight, "tabs.mute": VolumeSlash, "tabs.detach": ArrowUpRightFromSquare, "tabs.close": Xmark, "channel": Globe, "channel-qr": QrCode, "channel-web": Globe }[item.id])
    ?? (item.id.startsWith("qr:") ? QrCode : item.id.startsWith("web:") || item.id.startsWith("entry:") ? Globe
      : /返回|后退/.test(item.text) ? ArrowLeft : /前进/.test(item.text) ? ArrowRight
      : /新建/.test(item.text) ? SquarePlus : /刷新|重试/.test(item.text) ? ArrowRotateRight
      : /静音/.test(item.text) ? VolumeSlash : /关闭/.test(item.text) ? Xmark
      : /最近|恢复/.test(item.text) ? ClockArrowRotateLeft : /网页|渠道/.test(item.text) ? Globe : Layers);
  if (item.siteIcon && /^[a-z0-9-]+$/.test(item.siteIcon) && failedKey !== item.siteIcon)
    return <img className="menu-item-icon menu-item-site-icon" src={`/site-icons/${item.siteIcon}`} alt="" aria-hidden="true" onError={() => setFailedKey(item.siteIcon!)} />;
  return <Icon className="menu-item-icon" aria-hidden="true" />;
}

export default function Overlay() {
  const state = useHost(), content = state.overlay;
  const keyboard = useRef(false);
  const [query, setQuery] = useState("");
  useEffect(() => setQuery(""), [content?.id]);
  const items = (content?.items || []).filter((item) => !query || item.text.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()));
  useSurfaceReady();
  useLayoutEffect(() => {
    if (!content) return;
    document.documentElement.dataset.overlayKind = content.kind;
    let lastSize = "", frame = 0, motionUntil = 0;
    const measure = () => {
      const element = document.querySelector<HTMLElement>(content.kind === "menu" ? ".dock-menu-popover" : content.kind === "toast" ? ".shell-notifications" : ".dock-tooltip");
      if (!element) return;
      if (content.kind === "menu" && !element.querySelector('[role="menuitem"]')) return;
      const toasts = [...element.querySelectorAll<HTMLElement>('.toast:not([data-exiting="true"])')];
      if (content.kind === "toast" && !toasts.length) return;
      const toastHeight = Math.max(0, ...toasts.map((toast) => {
        const style = getComputedStyle(toast);
        const expanded = toast.dataset.expanded === "true";
        return (parseFloat(style.getPropertyValue(expanded ? "--toast-height" : "--front-height")) || toast.offsetHeight) +
          (parseFloat(style.getPropertyValue(expanded ? "--offset-expanded" : "--offset-collapsed")) || 0);
      }));
      // Enter animations transform the visual bounds. Measure layout dimensions
      // so a small first animation frame cannot collapse the native popup.
      const size = { width: content.kind === "toast" ? 380 : element.offsetWidth + 8,
        height: content.kind === "toast" ? toastHeight + 32 : element.offsetHeight + 8 };
      const regions = (content.kind === "toast" ? toasts.slice(-3) : [element]).map((panel) => {
        const rect = panel.getBoundingClientRect(), style = getComputedStyle(panel);
        const scaleX = panel.offsetWidth ? rect.width / panel.offsetWidth : 1;
        const scaleY = panel.offsetHeight ? rect.height / panel.offsetHeight : 1;
        return { x: rect.left, y: rect.top,
          width: rect.width, height: rect.height,
          radius: (parseFloat(style.borderTopLeftRadius) || 0) * Math.min(scaleX, scaleY) };
      }).filter((panel) => panel.width > 0 && panel.height > 0);
      if (!regions.length) return;
      const message = { ...size, regions, overlayId: content.id };
      const key = JSON.stringify(message);
      if (lastSize !== key) { lastSize = key; send("overlay.size", message); }
    };
    let panel: Element | null = null;
    const observer = new ResizeObserver(measure);
    const watch = () => {
      const next = document.querySelector(content.kind === "menu" ? ".dock-menu-popover" : content.kind === "toast" ? ".shell-notifications" : ".dock-tooltip");
      if (next && next !== panel) { if (panel) observer.unobserve(panel); panel = next; observer.observe(next); }
      if (content.kind === "toast") next?.querySelectorAll('.toast').forEach((toast) => observer.observe(toast));
      measure();
    };
    const animate = () => { watch(); if (performance.now() < motionUntil) frame = requestAnimationFrame(animate); else frame = 0; };
    const changed = () => {
      watch();
      // Transform-only toast animations do not trigger ResizeObserver. Keep
      // the HWND cutout on the actual cards throughout entering and stacking.
      if (content.kind === "toast") { motionUntil = performance.now() + 500; if (!frame) frame = requestAnimationFrame(animate); }
    };
    const mutation = new MutationObserver(changed); mutation.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ["style", "data-expanded", "data-entering", "data-exiting"] });
    frame = requestAnimationFrame(() => { frame = 0; changed(); });
    window.addEventListener("resize", changed);
    return () => { observer.disconnect(); mutation.disconnect(); cancelAnimationFrame(frame); window.removeEventListener("resize", changed); };
  }, [content, query]);
  useEffect(() => {
    const key = (event: KeyboardEvent) => {
      keyboard.current = true;
      if (event.key === "Escape") send("overlay.close", { overlayId: content?.id, restoreFocus: true });
    };
    const pointer = () => { keyboard.current = false; };
    window.addEventListener("keydown", key, true);
    window.addEventListener("pointerdown", pointer, true);
    return () => { window.removeEventListener("keydown", key, true); window.removeEventListener("pointerdown", pointer, true); };
  }, [content?.id]);
  useEffect(() => {
    if (!content?.closing) return;
    const timer = setTimeout(() => send("overlay.exited", { overlayId: content.id }), motionEnabled(state.animations) ? 175 : 0);
    return () => clearTimeout(timer);
  }, [content?.id, content?.closing, state.animations]);
  if (!content) return null;
  if (content.kind === "toast") return <Notifications />;
  if (content.kind === "tooltip") return (
    <Tooltip key={content.id} isOpen><Button className="overlay-anchor" aria-label={content.label} />
      <Tooltip.Content className="dock-tooltip" placement="bottom start" offset={0} containerPadding={4} shouldFlip={false}>{content.label}</Tooltip.Content>
    </Tooltip>
  );
  return (
    <Dropdown isOpen onOpenChange={(open) => { if (!open && !content.closing) send("overlay.close", { overlayId: content.id, restoreFocus: keyboard.current }); }}>
      <Button className="overlay-anchor" aria-label={content.label} />
      <Dropdown.Popover className="dock-menu-popover" data-closing={content.closing || undefined} placement="bottom start" offset={0} shouldFlip={false} containerPadding={4}
        style={{ "--menu-max-width": `${content.maxWidth ?? 424}px`, "--menu-max-height": `${content.maxHeight ?? 560}px` } as CSSProperties}>
        <div key={content.id} className="dock-menu-page" data-direction={content.direction}>
        {content.searchable && <SearchField aria-label="搜索标签或恢复历史" value={query} onChange={setQuery} variant="secondary" className="dock-menu-search">
          <SearchField.Group><SearchField.SearchIcon /><SearchField.Input placeholder="搜索昵称或渠道…" /><SearchField.ClearButton /></SearchField.Group>
        </SearchField>}
        <Dropdown.Menu aria-label={content.label} onAction={(key) => send("overlay.choose", { key: String(key), overlayId: content.id, keyboard: keyboard.current })}>
          {[...new Set(items.map((item) => item.group || ""))].map((group) => (
            <Dropdown.Section key={group}>
              {group && <Header>{group}</Header>}
              {items.filter((item) => (item.group || "") === group).map((item) => (
                <Dropdown.Item id={item.id} key={item.id} textValue={item.text} isDisabled={item.disabled} shouldCloseOnSelect={false} variant={item.danger ? "danger" : undefined}>
                  <MenuIcon item={item} /><Label>{item.text}</Label><span className="menu-check" aria-hidden="true">{item.selected && <Check />}</span>{item.submenu && <ChevronRight className="menu-next" aria-hidden="true" />}
                </Dropdown.Item>
              ))}
            </Dropdown.Section>
          ))}
          {!items.length && <Dropdown.Item id="empty" isDisabled textValue="未找到匹配的账号"><Label>未找到匹配的账号</Label></Dropdown.Item>}
        </Dropdown.Menu>
        </div>
      </Dropdown.Popover>
    </Dropdown>
  );
}
