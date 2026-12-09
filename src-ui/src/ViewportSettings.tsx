import { useEffect, useRef, useState } from "react";
import { Button, Card, Label, ListBox, NumberField, Select, Slider } from "@heroui/react";
import { send, useHost } from "./bridge";

export function ViewportSettings() {
  const { viewport } = useHost();
  const [percent, setPercent] = useState(viewport?.percent ?? 100);
  const dragging = useRef(false);
  useEffect(() => { if (!dragging.current && viewport) setPercent(viewport.percent); }, [viewport?.percent]);
  if (!viewport) return null;
  const commit = (value: number) => {
    dragging.current = false;
    if (!Number.isFinite(value)) { setPercent(viewport.percent); return; }
    const next = Math.round(Math.min(150, Math.max(25, value)) * 100) / 100;
    setPercent(next); send("viewport.scale", { value: next });
  };
  return <Card className="setting-card viewport-settings">
    <Card.Header><Card.Title>游戏画面适配</Card.Title><Card.Description>选择显示模式；手动模式支持滑块、百分比和游戏四角调整框。</Card.Description></Card.Header>
    <Card.Content className="setting-controls">
      <Select aria-label="显示模式" selectedKey={String(viewport.mode)} onSelectionChange={(key) => send("viewport.mode", { value: Number(key) })}>
        <Label>显示模式</Label><Select.Trigger><Select.Value /><Select.Indicator /></Select.Trigger>
        <Select.Popover className="shell-choice-popover" placement="bottom start" containerPadding={8} offset={6}><ListBox>{["无", "智能匹配", "手动调整"].map((label, i) => <ListBox.Item id={String(i)} key={i} textValue={label}>{label}<ListBox.ItemIndicator /></ListBox.Item>)}</ListBox></Select.Popover>
      </Select>
      {viewport.mode === 2 && <div className="viewport-manual">
        <Slider aria-label="画面缩放" minValue={25} maxValue={150} step={1} value={percent}
          onChange={(value) => { dragging.current = true; setPercent(Number(value)); }} onChangeEnd={(value) => commit(Number(value))}>
          <Label>画面缩放（25%–150%）</Label><Slider.Output>{({ state }) => `${state.values[0]}%`}</Slider.Output>
          <Slider.Track><Slider.Fill /><Slider.Thumb /></Slider.Track>
        </Slider>
        <NumberField aria-label="缩放比例（%）" minValue={25} maxValue={150} step={1} value={percent} onChange={commit}>
          <Label>缩放比例（%）</Label><NumberField.Group><NumberField.DecrementButton /><NumberField.Input /><NumberField.IncrementButton /></NumberField.Group>
        </NumberField>
        <div className="actions"><Button variant="secondary" onPress={() => send("viewport.handles", { value: !viewport.handles })}>{viewport.handles ? "隐藏调整框" : "显示调整框"}</Button>
          <Button variant="tertiary" onPress={() => commit(100)}>恢复最大游戏区域</Button></div>
        <p className="setting-text">100% 为最大适配尺寸；超过 100% 的部分会被裁剪。调整框显示在游戏画面四角。</p>
      </div>}
    </Card.Content>
  </Card>;
}
