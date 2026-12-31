import { useEffect, useId, useRef, type ComponentProps } from "react";
import { Button, Tooltip } from "@heroui/react";
import { PressableFeedback } from "@heroui-pro/react/pressable-feedback";
import { send, openOverlay } from "./bridge";

export function IconButton(props: ComponentProps<typeof Button>) {
  const id = useId(),
    label = props["aria-label"] || "操作";
  const button = useRef<HTMLButtonElement>(null);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const isTabs = document.documentElement.dataset.surface === "tabs";
  const close = () => { clearTimeout(timer.current); timer.current = undefined; if (isTabs) send("overlay.close", { token: id }); };
  const prepare = (delay: number) => {
    clearTimeout(timer.current);
    send("overlay.prepare");
    timer.current = setTimeout(() => {
      timer.current = undefined;
      if (button.current) openOverlay("tooltip", button.current, { token: id, label });
    }, delay);
  };
  useEffect(() => () => { clearTimeout(timer.current); if (isTabs) send("overlay.close", { token: id }); }, [id, isTabs]);
  // The visible HeroUI Tooltip lives in another HWND. A hidden local Tooltip
  // root cannot track that lease or its focus changes when a menu replaces it.
  const control = <Button {...props} ref={button} isIconOnly onHoverStart={(event) => {
    if (isTabs) prepare(600);
    props.onHoverStart?.(event);
  }} onHoverEnd={(event) => { close(); props.onHoverEnd?.(event); }} onFocus={(event) => {
    // Window activation and owner focus restoration can focus a title-bar
    // button without keyboard intent. Do not revive an expired popup cache for
    // that programmatic focus; hover and visible keyboard focus still prewarm.
    if (isTabs && event.currentTarget.matches(":focus-visible")) prepare(0);
    props.onFocus?.(event);
  }} onBlur={(event) => { close(); props.onBlur?.(event); }} onPress={(event) => {
    close(); props.onPress?.(event);
  }}>{(render) => <><PressableFeedback.Ripple />{typeof props.children === "function" ? props.children(render) : props.children}</>}</Button>;
  return isTabs ? control : <Tooltip delay={600}>{control}<Tooltip.Content>{label}</Tooltip.Content></Tooltip>;
}
