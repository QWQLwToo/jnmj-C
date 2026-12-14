import { useEffect, useMemo, useRef } from "react";
import { Button, Input } from "@heroui/react";
import { Terminal as TerminalIcon } from "@gravity-ui/icons";
import { send, useHost, useOperationCounts, useOutput, useSurfaceReady } from "./bridge";
type View = NonNullable<ReturnType<typeof useHost>["terminalView"]>;
const origins = { Client: "客户端", Daxiaochao: "小抄", Jinnangdai: "锦囊袋", CustomPlugin: "自定义插件", ChannelProtocol: "渠道" };
const results = { Accepted: "已发起", Success: "成功", Cancelled: "已取消", Failure: "失败" };

export function Terminal() {
  const state = useHost(), lines = useOutput(), output = useRef<HTMLDivElement>(null);
  const counts = useOperationCounts();
  const view: View = state.terminalView || { query: "", paused: false, errors: false, follow: true };
  const change = (patch: Partial<View>) => send("terminal.view", patch);
  const slots = useMemo(() => [...new Set(lines.flatMap(line => line.slot == null ? [] : [String(line.slot)]))].sort((first, second) => Number(first) - Number(second)), [lines]);
  const shown = useMemo(() => lines.filter((line) => (!view.errors || /WARN|ERROR/.test(line.level)) &&
    (!view.source || line.source === view.source) &&
    (!view.level || line.level.trim() === view.level) && (!view.slot || String(line.slot) === view.slot) &&
    `${line.text} ${line.category} ${line.source ? origins[line.source] : ""} ${line.action ?? ""} ${line.slot ?? ""} ${line.result ? results[line.result] : ""}`.toLowerCase().includes(view.query.toLowerCase())), [lines, view.errors, view.query, view.source, view.level, view.slot]);
  useEffect(() => { if (view.follow && output.current) output.current.scrollTop = output.current.scrollHeight; }, [shown, view.follow]);
  return <section className="terminal" aria-label="运行终端">
    <div className="terminal-tools">
      <span><TerminalIcon /> 运行终端</span>
      <Button size="sm" variant="ghost" onPress={() => change({ paused: !view.paused })}>{view.paused ? "继续" : "暂停"}</Button>
      <Button size="sm" variant="ghost" onPress={() => change({ follow: !view.follow })}>{view.follow ? "跟随中" : "跟随"}</Button>
      <Input aria-label="筛选终端输出" placeholder="筛选输出" value={view.query} onChange={(event) => change({ query: event.target.value })} />
      <select className="terminal-source" aria-label="按来源筛选" value={view.source ?? ""} onChange={(event) => change({ source: event.target.value })}>
        <option value="">全部来源</option>
        {Object.entries(origins).map(([key, label]) => <option key={key} value={key}>{label}</option>)}
      </select>
      <select className="terminal-source" aria-label="按级别筛选" value={view.level ?? ""} onChange={event => change({ level: event.target.value, errors: false })}>
        <option value="">全部级别</option><option value="INFO">信息</option><option value="OK">成功</option><option value="WARN">警告</option><option value="ERROR">错误</option>
      </select>
      <select className="terminal-source" aria-label="按卡槽筛选" value={view.slot ?? ""} onChange={event => change({ slot: event.target.value })}>
        <option value="">全部卡槽</option>{[...new Set([...slots, ...(view.slot ? [view.slot] : [])])].map(slot => <option key={slot} value={slot}>卡槽 {slot}</option>)}
      </select>
      <Button size="sm" variant="ghost" onPress={() => send("terminal.export")}>导出</Button>
      <Button size="sm" variant="ghost" onPress={() => send("terminal.clear")}>清屏</Button>
      <Button size="sm" variant="ghost" onPress={() => send("terminal.toggle")}>收起</Button>
    </div>
    <div className="terminal-counts" aria-label="本次运行的操作事件">
      <span>本次运行 {counts.total}</span><span>客户端 {counts.client}</span><span>小抄 {counts.daxiaochao}</span><span>锦囊袋 {counts.jinnangdai}</span><span>自定义插件 {counts.customPlugin ?? 0}</span>
      <Button size="sm" variant="ghost" aria-pressed={Boolean(view.diagnostics)} onPress={() => change({ diagnostics: !view.diagnostics })}>{view.diagnostics ? "关闭脚本诊断" : "采集脚本警告与错误"}</Button>
    </div>
    <div ref={output} className="terminal-output" role="log" aria-live="off">
      {shown.length === 0 && <p className="terminal-empty">{lines.length ? "没有符合筛选条件的记录" : "暂无运行输出"}</p>}
      {shown.map((line) => <p key={line.id} data-level={line.level.trim()}>
        <time>{line.time}</time><span>{line.level}</span><b>{line.source ? origins[line.source] : line.category}</b>
        <span className="terminal-message">{line.slot != null && `${line.slot} · `}{line.text}{line.result && ` · ${results[line.result]}`}</span>
      </p>)}
    </div>
  </section>;
}
export default function TerminalSurface() { useSurfaceReady(); return <Terminal />; }
