import { useEffect, useRef, useState } from "react";
import { flushSync } from "react-dom";
import { Label, ListBox, Select } from "@heroui/react";
import { motionEnabled, useHost } from "./bridge";

// React Aria normally retires the popover after its CSS exit animation.
// A suspended/occluded compositor may leave that animation pending. Bound
// retention so Escape never depends on animationend to release the focus scope.
export function ChoiceSelect({ label, showLabel = false, value, options, onChange, disabled, className }: {
  label: string; showLabel?: boolean; value: string; options: readonly string[];
  onChange(value: string): void; disabled?: boolean; className?: string;
}) {
  const { animations } = useHost();
  const [open, setOpen] = useState(false);
  const [epoch, setEpoch] = useState(0);
  const opened = useRef(false);
  const trigger = useRef<HTMLButtonElement>(null);
  const popover = useRef<HTMLDivElement>(null);
  const returnFocus = useRef(false);
  useEffect(() => {
    if (!open) return;
    const key = (event: KeyboardEvent) => {
      if (event.key === "Escape" && popover.current?.contains(event.target as Node)) returnFocus.current = true;
    };
    document.addEventListener("keydown", key, true);
    return () => document.removeEventListener("keydown", key, true);
  }, [open]);
  useEffect(() => {
    if (open || !opened.current) return;
    const timer = setTimeout(() => {
      flushSync(() => setEpoch(value => value + 1));
      if (returnFocus.current && document.activeElement === document.body)
        trigger.current?.focus({ preventScroll: true });
    }, motionEnabled(animations) ? 180 : 0);
    return () => clearTimeout(timer);
  }, [open, animations]);
  return <Select aria-label={label} className={className} selectedKey={value}
    isDisabled={disabled} isOpen={open} onOpenChange={next => { if (next) { opened.current = true; returnFocus.current = false; } setOpen(next); }}
    onSelectionChange={key => { if (key !== null) onChange(String(key)); }}>
    {showLabel && <Label>{label}</Label>}
    <Select.Trigger ref={trigger}><Select.Value /><Select.Indicator /></Select.Trigger>
    <Select.Popover ref={popover} key={epoch} className="shell-choice-popover" placement="bottom start" containerPadding={8} offset={6}>
      <ListBox>{options.map((text, index) => <ListBox.Item id={String(index)} key={index} textValue={text}>
        {text}<ListBox.ItemIndicator />
      </ListBox.Item>)}</ListBox>
    </Select.Popover>
  </Select>;
}
