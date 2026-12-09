import { memo, useEffect, useState } from "react";
import {
  Button,
  Card,
  Checkbox,
  Alert,
  Disclosure,
  Input,
  Label,
  ListBox,
  NumberField,
  Select,
  ProgressBar,
  Slider,
  Switch,
  TextField,
} from "@heroui/react";
import { send, type Node } from "./bridge";
const update = (id: string, value: unknown) => send("control", { id, value });
function InputNode({ node }: { node: Node }) {
  const [value, setValue] = useState(String(node.value ?? ""));
  useEffect(() => setValue(String(node.value ?? "")), [node.value]);
  return (
    <TextField
      aria-label={node.text || "输入"}
      isDisabled={node.disabled}
      value={value}
      onKeyDown={(event) => { if (event.key === "Enter") (event.target as HTMLElement).blur(); }}
      onChange={(v) => {
        setValue(v);
        update(node.id, v);
      }}
    >
      {node.text && <Label>{node.text}</Label>}
      <Input
        type="text"
        placeholder={node.text}
      />
    </TextField>
  );
}
function NumberNode({ node, label }: { node: Node; label?: string }) {
  const [value, setValue] = useState(Number(node.value ?? 0));
  useEffect(() => setValue(Number(node.value ?? 0)), [node.value]);
  return <NumberField aria-label={node.text || label || "数值"} value={value} minValue={node.min} maxValue={node.max}
    step={node.step || 1} isDisabled={node.disabled} onChange={next => {
      if (!Number.isFinite(next)) { setValue(Number(node.value ?? 0)); return; }
      setValue(next); update(node.id, next);
    }}>
    {node.text && <Label>{node.text}</Label>}
    <NumberField.Group><NumberField.DecrementButton aria-label="减小数值" /><NumberField.Input /><NumberField.IncrementButton aria-label="增大数值" /></NumberField.Group>
  </NumberField>;
}
function SliderNode({ node, label }: { node: Node; label?: string }) {
  const [value, setValue] = useState(Number(node.value));
  useEffect(() => setValue(Number(node.value)), [node.value]);
  return <Slider aria-label={node.text || label || "数值"} minValue={node.min ?? 0} maxValue={node.max ?? 100}
    step={node.step || 1} value={value} onChange={(v) => setValue(Number(v))}
    onChangeEnd={(v) => update(node.id, v)} isDisabled={node.disabled}>
    <Slider.Output /><Slider.Track><Slider.Fill /><Slider.Thumb /></Slider.Track>
  </Slider>;
}
export const NodeView = memo(function NodeView({
  node,
  label,
}: {
  node: Node;
  label?: string;
}) {
  const children = node.children || [];
  switch (node.kind) {
    case "hero-header":
      return null;
    case "hero-card":
      return (
        <Card className="setting-card">
          <Card.Header>
            <Card.Title>{children[0]?.text}</Card.Title>
            <Card.Description>{children[1]?.text}</Card.Description>
          </Card.Header>
          <Card.Content className="setting-controls">
            {children.slice(2).map((c) => (
              <NodeView key={c.id} node={c} label={children[0]?.text} />
            ))}
          </Card.Content>
        </Card>
      );
    case "text":
      return node.text ? <p className="setting-text">{node.text}</p> : null;
    case "image":
      return (
        <img
          className="background-preview"
          src={String(node.value)}
          alt={node.text}
        />
      );
    case "switch":
      return (
        <Switch
          aria-label={node.text || label || "开关"}
          isSelected={Boolean(node.value)}
          isDisabled={node.disabled}
          onChange={(v) => update(node.id, v)}
        >
          <Switch.Content>
            <Switch.Control>
              <Switch.Thumb />
            </Switch.Control>
            {node.text || "启用"}
          </Switch.Content>
        </Switch>
      );
    case "checkbox":
      return (
        <Checkbox
          isSelected={Boolean(node.value)}
          isDisabled={node.disabled}
          onChange={(v) => update(node.id, v)}
        >
          <Checkbox.Content>
            <Checkbox.Control>
              <Checkbox.Indicator />
            </Checkbox.Control>
            {node.text}
          </Checkbox.Content>
        </Checkbox>
      );
    case "select":
      return (
        <Select
          aria-label={node.text || label || "选项"}
          className="setting-select"
          selectedKey={String(node.value)}
          onSelectionChange={(v) => { if (v !== null) update(node.id, Number(v)); }}
          isDisabled={node.disabled}
        >
          <Select.Trigger>
            <Select.Value />
            <Select.Indicator />
          </Select.Trigger>
          <Select.Popover className="shell-choice-popover" placement="bottom start" containerPadding={8} offset={6}>
            <ListBox>
              {node.options?.map((o, i) => (
                <ListBox.Item id={String(i)} textValue={o} key={i}>
                  {o}
                  <ListBox.ItemIndicator />
                </ListBox.Item>
              ))}
            </ListBox>
          </Select.Popover>
        </Select>
      );
    case "button":
      return node.text ? (
        <Button
          size="sm"
          variant={
            /删除|清空|卸载/.test(node.text)
              ? "danger-soft"
              : /应用|安装|登录|切换/.test(node.text)
                ? "primary"
                : "secondary"
          }
          isDisabled={node.disabled}
          onPress={() => update(node.id, null)}
        >
          {node.text}
        </Button>
      ) : null;
    case "slider":
      return <SliderNode node={node} label={label} />;
    case "input":
      return <InputNode node={node} />;
    case "number":
      return <NumberNode node={node} label={label} />;
    case "notice":
      return (
        <Alert className="notice" status={node.value === "danger" || node.value === "warning" || node.value === "success" ? node.value : "default"}>
          <Alert.Content>
          {node.heading && <Alert.Title>{node.heading}</Alert.Title>}
          {node.text && <Alert.Description>{node.text}</Alert.Description>}
          {children.map((c) => (
            <NodeView node={c} key={c.id} />
          ))}
          </Alert.Content>
        </Alert>
      );
    case "expander":
      return (
        <Disclosure className="settings-details" isExpanded={Boolean(node.value)} onExpandedChange={(value) => update(node.id, value)}>
          <Disclosure.Heading><Disclosure.Trigger>{node.text}<Disclosure.Indicator /></Disclosure.Trigger></Disclosure.Heading>
          <Disclosure.Content><div className="setting-group">
            {children.map((c) => (
              <NodeView node={c} key={c.id} />
            ))}
          </div></Disclosure.Content>
        </Disclosure>
      );
    case "progress":
      return (
        <ProgressBar
          className="setting-progress"
          value={typeof node.value === "number" ? node.value : undefined}
          isIndeterminate={node.value == null}
          minValue={node.min} maxValue={node.max}
          aria-label="正在处理"
        ><ProgressBar.Track><ProgressBar.Fill /></ProgressBar.Track></ProgressBar>
      );
    default:
      return (
        <div
          className={
            node.kind === "actions"
              ? "actions"
              : node.kind === "media"
                ? "media-layout"
                : "setting-group"
          }
        >
          {children.map((c) => (
            <NodeView node={c} key={c.id} label={label} />
          ))}
        </div>
      );
  }
});
