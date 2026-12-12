import { memo, useEffect, useState } from "react";
import {
  Button,
  Card,
  Checkbox,
  Alert,
  Accordion,
  Input,
  Label,
  NumberField,
  ProgressBar,
  Slider,
  Switch,
  TextField,
} from "@heroui/react";
import { send, type Node } from "./bridge";
import { ChoiceSelect } from "./ChoiceSelect";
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
        <ChoiceSelect
          label={node.text || label || "选项"}
          className="setting-select"
          value={String(node.value)} options={node.options ?? []}
          onChange={v => update(node.id, Number(v))}
          disabled={node.disabled}
        />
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
        <Alert className="notice" status={node.value === "danger" || node.value === "warning" || node.value === "success" || node.value === "accent" ? node.value : "default"}>
          <Alert.Indicator />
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
        <Accordion className="settings-details" expandedKeys={node.value ? [node.id] : []} onExpandedChange={(keys) => update(node.id, keys.has(node.id))}>
          <Accordion.Item id={node.id}>
            <Accordion.Heading><Accordion.Trigger>{node.text}<Accordion.Indicator /></Accordion.Trigger></Accordion.Heading>
            <Accordion.Panel><Accordion.Body><div className="setting-group">
              {children.map((c) => <NodeView node={c} key={c.id} />)}
            </div></Accordion.Body></Accordion.Panel>
          </Accordion.Item>
        </Accordion>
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
